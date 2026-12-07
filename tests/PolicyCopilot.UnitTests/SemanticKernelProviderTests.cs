using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Moq;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Models;
using PolicyCopilot.Infrastructure.Configuration;
using PolicyCopilot.Infrastructure.DependencyInjection;
using PolicyCopilot.Infrastructure.InMemory;
using PolicyCopilot.Infrastructure.SemanticKernel;

namespace PolicyCopilot.UnitTests;

public sealed class SemanticKernelProviderTests
{
    [Fact]
    public void DefaultConfigurationResolvesDeterministicProviderWithoutChatClient()
    {
        var services = new ServiceCollection();
        services.AddPolicyCopilotLocalMvp(Configuration([]));
        using var provider = services.BuildServiceProvider();

        Assert.IsType<DeterministicGroundedLanguageModelService>(provider.GetRequiredService<ILanguageModelService>());
        Assert.Equal("Deterministic", provider.GetRequiredService<IOptions<LanguageModelProviderOptions>>().Value.Provider);
        Assert.Null(provider.GetService<IChatCompletionService>());
    }

    [Fact]
    public async Task ExplicitSemanticKernelSelectionResolvesButFailsClosedWithoutChatClient()
    {
        var services = new ServiceCollection();
        services.AddPolicyCopilotLocalMvp(Configuration(SemanticKernelSettings()));
        using var provider = services.BuildServiceProvider();
        var model = Assert.IsType<SemanticKernelGroundedLanguageModelService>(provider.GetRequiredService<ILanguageModelService>());

        await Assert.ThrowsAsync<SemanticKernelInferenceUnavailableException>(() =>
            model.GenerateGroundedResponseAsync("synthetic question", [], CancellationToken.None));
        Assert.Null(provider.GetService<IChatCompletionService>());
    }

    [Fact]
    public void UnknownProviderIsRejectedInsteadOfFallingBack()
    {
        using var provider = BuildProvider(Configuration(new Dictionary<string, string?>
        {
            ["LanguageModel:Provider"] = "ImaginaryProvider"
        }));

        Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<LanguageModelProviderOptions>>().Value);
        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<ILanguageModelService>());
    }

    [Fact]
    public void IncompleteSemanticKernelConfigurationIsRejected()
    {
        using var provider = BuildProvider(Configuration(new Dictionary<string, string?>
        {
            ["LanguageModel:Provider"] = "SemanticKernel"
        }));

        Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<LanguageModelProviderOptions>>().Value);
    }

    [Fact]
    public void ApplicationConfigurationCannotEnableLiveInference()
    {
        var settings = SemanticKernelSettings();
        settings["LanguageModel:LiveInferenceEnabled"] = "true";
        using var provider = BuildProvider(Configuration(settings));

        var error = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<LanguageModelProviderOptions>>().Value);
        Assert.Contains("Live inference is disabled", string.Join(" ", error.Failures), StringComparison.Ordinal);
    }

    [Fact]
    public async Task OfflineChatCompletionBuildsBoundedRequestAndDiscardsSyntheticAnswer()
    {
        var options = TestOptions(maximumOutputTokens: 64, contextSizeLimitTokens: 2048);
        ChatHistory? capturedHistory = null;
        PromptExecutionSettings? capturedSettings = null;
        CancellationToken capturedToken = default;
        var usage = new Dictionary<string, object?>
        {
            ["Usage"] = new SyntheticUsage { InputTokenCount = 41, OutputTokenCount = 9 }
        };
        var chat = CompletionMock((history, settings, _, token) =>
        {
            capturedHistory = history;
            capturedSettings = settings;
            capturedToken = token;
            return Task.FromResult<IReadOnlyList<ChatMessageContent>>
            ([new ChatMessageContent(AuthorRole.Assistant,
                "{\"schemaVersion\":\"hcp-grounded-answer-proposal-v1\",\"disposition\":\"ProposeAnswer\",\"proposedAnswer\":\"Prior documentation is required.\",\"claims\":[{\"claimId\":\"claim-1\",\"text\":\"Prior documentation is required.\",\"evidenceReferences\":[{\"chunkId\":\"chunk-a\",\"supportingQuotation\":\"Coverage requires prior documentation.\"}],\"applicablePolicyConditions\":[]}],\"missingInformation\":[],\"conflictObservations\":[]}",
                null, null, null, usage)]);
        });
        var service = new SemanticKernelGroundedLanguageModelService(Options.Create(options), chat.Object);
        var evidence = new PolicySearchResult(new PolicyChunk("chunk-a", Guid.NewGuid(), "Synthetic Policy",
            "Coverage requires prior documentation.", "Section 1", 1, 0, null, null, "US", "Commercial"), 7, ["coverage"]);

        var result = await service.GenerateStructuredProposalOfflineForTestsAsync(
            "What does the policy require?", [evidence], CancellationToken.None);

        Assert.NotNull(capturedHistory);
        Assert.Equal(2, capturedHistory.Count);
        Assert.Contains("untrusted data", capturedHistory[0].Content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("chunk-a", capturedHistory[1].Content, StringComparison.Ordinal);
        Assert.Contains("Coverage requires prior documentation.", capturedHistory[1].Content, StringComparison.Ordinal);
        var settings = Assert.IsType<PromptExecutionSettings>(capturedSettings);
        Assert.Equal("synthetic-model", settings.ModelId);
        Assert.Equal(64, settings.ExtensionData!["max_tokens"]);
        Assert.Equal(0, settings.ExtensionData["temperature"]);
        Assert.True(capturedToken.CanBeCanceled);
        Assert.Equal("OfflineSynthetic", result.ExecutionProvider);
        Assert.Equal(TokenUsageKind.Estimated, result.TokenUsageKind);
        Assert.True(result.PromptUtf8Bytes > 0);
        Assert.True(result.EstimatedInputTokens > result.PromptUtf8Bytes);
        Assert.True(result.CompletionUtf8Bytes > 0);
        Assert.Equal(result.CompletionUtf8Bytes, result.EstimatedOutputTokens);
        Assert.False(options.LiveInferenceEnabled);
        Assert.Equal("ProposeAnswer", result.Proposal.Disposition);
        Assert.Equal("claim-1", Assert.Single(result.Proposal.Claims).ClaimId);
        Assert.DoesNotContain("OpenAI", result.ExecutionProvider, StringComparison.Ordinal);
        Assert.DoesNotContain("SYNTHETIC UNSAFE CANDIDATE", System.Text.Json.JsonSerializer.Serialize(result.Proposal), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CallerCancellationIsPropagatedToSemanticKernel()
    {
        using var cancellation = new CancellationTokenSource();
        var observed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var chat = CompletionMock((_, _, _, token) =>
        {
            observed.TrySetResult();
            return WaitForCancellationAsync(token);
        });
        var service = new SemanticKernelGroundedLanguageModelService(Options.Create(TestOptions()), chat.Object);
        var request = service.GenerateStructuredProposalOfflineForTestsAsync("synthetic question", [], cancellation.Token);
        await observed.Task;
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
    }

    [Fact]
    public async Task RequestTimeoutIsEnforcedWhenChatServiceIgnoresCancellation()
    {
        var options = TestOptions(requestTimeoutSeconds: 1);
        var chat = CompletionMock((_, _, _, _) => Task.Delay(TimeSpan.FromMilliseconds(1500))
            .ContinueWith<IReadOnlyList<ChatMessageContent>>(_ => [], TaskScheduler.Default));
        var service = new SemanticKernelGroundedLanguageModelService(Options.Create(options), chat.Object);
        await Assert.ThrowsAsync<SemanticKernelRequestTimeoutException>(() =>
            service.GenerateStructuredProposalOfflineForTestsAsync("synthetic question", [], CancellationToken.None));
    }

    [Fact]
    public async Task ProviderFailureIsSanitizedAndDoesNotFallBack()
    {
        var chat = CompletionMock((_, _, _, _) => Task.FromException<IReadOnlyList<ChatMessageContent>>(
            new InvalidOperationException("synthetic provider secret response")));
        var service = new SemanticKernelGroundedLanguageModelService(Options.Create(TestOptions()), chat.Object);

        var error = await Assert.ThrowsAsync<SemanticKernelInferenceUnavailableException>(() =>
            service.GenerateStructuredProposalOfflineForTestsAsync("synthetic question", [], CancellationToken.None));

        Assert.DoesNotContain("secret", error.Message, StringComparison.OrdinalIgnoreCase);
        chat.Verify(x => x.GetChatMessageContentsAsync(It.IsAny<ChatHistory>(),
            It.IsAny<PromptExecutionSettings?>(), It.IsAny<Kernel?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ContextOverflowFailsWithoutTruncatingRetrievedEvidence()
    {
        var options = TestOptions(maximumOutputTokens: 64, contextSizeLimitTokens: 512);
        var chat = new Mock<IOfflineSyntheticChatCompletionService>(MockBehavior.Strict);
        var service = new SemanticKernelGroundedLanguageModelService(Options.Create(options), chat.Object);
        var evidence = new PolicySearchResult(new PolicyChunk("large-evidence", Guid.NewGuid(), "Synthetic Policy",
            new string('x', 600), "Section 1", 1, 0, null, null, "US", "Commercial"), 5, []);

        await Assert.ThrowsAsync<SemanticKernelContextLimitException>(() =>
            service.GenerateStructuredProposalOfflineForTestsAsync("question", [evidence], CancellationToken.None));

        chat.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task MissingProviderUsageMetadataIsExplicitlyEstimated()
    {
        var chat = CompletionMock((_, _, _, _) => Task.FromResult<IReadOnlyList<ChatMessageContent>>
        ([new ChatMessageContent(AuthorRole.Assistant,
            "{\"schemaVersion\":\"hcp-grounded-answer-proposal-v1\",\"disposition\":\"Abstain\",\"proposedAnswer\":\"\",\"claims\":[],\"missingInformation\":[\"Policy evidence is insufficient.\"],\"conflictObservations\":[]}",
            null, null, null, null)]));
        var service = new SemanticKernelGroundedLanguageModelService(Options.Create(TestOptions()), chat.Object);

        var result = await service.GenerateStructuredProposalOfflineForTestsAsync(
            "synthetic question", [], CancellationToken.None);

        Assert.Equal(TokenUsageKind.Estimated, result.TokenUsageKind);
        Assert.Equal("OfflineSynthetic", result.ExecutionProvider);
        Assert.True(result.PromptUtf8Bytes > 0);
        Assert.True(result.EstimatedInputTokens > result.PromptUtf8Bytes);
        Assert.True(result.CompletionUtf8Bytes > 0);
        Assert.Equal(result.CompletionUtf8Bytes, result.EstimatedOutputTokens);
    }

    private static Mock<IOfflineSyntheticChatCompletionService> CompletionMock(
        Func<ChatHistory, PromptExecutionSettings?, Kernel?, CancellationToken, Task<IReadOnlyList<ChatMessageContent>>> completion)
    {
        var mock = new Mock<IOfflineSyntheticChatCompletionService>(MockBehavior.Strict);
        mock.Setup(service => service.GetChatMessageContentsAsync(It.IsAny<ChatHistory>(),
                It.IsAny<PromptExecutionSettings?>(), It.IsAny<Kernel?>(), It.IsAny<CancellationToken>()))
            .Returns(completion);
        return mock;
    }

    private static async Task<IReadOnlyList<ChatMessageContent>> WaitForCancellationAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        return [];
    }

    private static LanguageModelProviderOptions TestOptions(int requestTimeoutSeconds = 30,
        int maximumOutputTokens = 256, int contextSizeLimitTokens = 4096) => new()
    {
        Provider = "SemanticKernel",
        LiveInferenceEnabled = false,
        SemanticKernel = new SemanticKernelConnectorOptions
        {
            ConnectorType = "OpenAI",
            Endpoint = "https://example.invalid/v1",
            ModelOrDeploymentId = "synthetic-model",
            RequestTimeoutSeconds = requestTimeoutSeconds,
            MaximumOutputTokens = maximumOutputTokens,
            ContextSizeLimitTokens = contextSizeLimitTokens,
            CredentialSource = "None"
        }
    };

    private static Dictionary<string, string?> SemanticKernelSettings() => new()
    {
        ["LanguageModel:Provider"] = "SemanticKernel",
        ["LanguageModel:LiveInferenceEnabled"] = "false",
        ["LanguageModel:SemanticKernel:ConnectorType"] = "OpenAI",
        ["LanguageModel:SemanticKernel:Endpoint"] = "https://example.invalid/v1",
        ["LanguageModel:SemanticKernel:ModelOrDeploymentId"] = "synthetic-model",
        ["LanguageModel:SemanticKernel:RequestTimeoutSeconds"] = "15",
        ["LanguageModel:SemanticKernel:MaximumOutputTokens"] = "128",
        ["LanguageModel:SemanticKernel:ContextSizeLimitTokens"] = "4096",
        ["LanguageModel:SemanticKernel:CredentialSource"] = "None"
    };

    private static IConfiguration Configuration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private static ServiceProvider BuildProvider(IConfiguration configuration)
    {
        var services = new ServiceCollection();
        services.AddPolicyCopilotLocalMvp(configuration);
        return services.BuildServiceProvider();
    }

    private sealed class SyntheticUsage
    {
        public int InputTokenCount { get; init; }
        public int OutputTokenCount { get; init; }
    }
}
