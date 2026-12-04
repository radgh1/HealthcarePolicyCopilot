using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.Validation;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Models;
using PolicyCopilot.Infrastructure.DependencyInjection;
using PolicyCopilot.Infrastructure.Configuration;
using PolicyCopilot.Infrastructure.InMemory;
using PolicyCopilot.Infrastructure.SemanticKernel;

namespace PolicyCopilot.UnitTests;

public sealed class OllamaLocalPilotConnectorTests
{
    private const string Model = "llama2:latest";
    private const string Digest = "78e26419b4469263f75331927a00a0284ef6544c1975b826b15abdaef17bb962";
    private static readonly Uri Loopback = new("http://127.0.0.1:11434/");

    [Theory]
    [InlineData("https://ollama.com")]
    [InlineData("http://localhost:11434")]
    [InlineData("http://192.168.1.15:11434")]
    [InlineData("http://127.0.0.1:11434/v1")]
    [InlineData("http://127.0.0.1:11434/?token=secret")]
    public void RemoteDnsOrNonRootEndpointIsRejected(string endpoint)
    {
        using var ledger = new LedgerScope();
        Assert.Throws<ArgumentException>(() => new OllamaLocalChatCompletionService(
            Options(new Uri(endpoint)), ledger.Ledger, new StubHandler(_ => Response("{}"))));
    }

    [Fact]
    public void SafeTransportDisablesRedirectsAndProxyForwarding()
    {
        using var handler = OllamaLocalChatCompletionService.CreateSafeHandler(Loopback);

        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseProxy);
        Assert.False(handler.UseCookies);
        Assert.Null(handler.Credentials);
        Assert.False(handler.PreAuthenticate);
    }

    [Fact]
    public async Task RequestContainsExplicitLocalModelSchemaAndBoundedNonStreamingSettings()
    {
        using var ledger = new LedgerScope();
        string? requestBody = null;
        Uri? requestUri = null;
        HttpMethod? requestMethod = null;
        var handler = new StubHandler(async (request, _) =>
        {
            requestUri = request.RequestUri;
            requestMethod = request.Method;
            requestBody = await request.Content!.ReadAsStringAsync();
            return Response(ModelResponse("synthetic offline test response"));
        });
        using var connector = new OllamaLocalChatCompletionService(Options(), ledger.Ledger, handler);

        var completions = await connector.GetChatMessageContentsAsync(History(), Settings());

        Assert.Single(completions);
        using var json = JsonDocument.Parse(requestBody!);
        var root = json.RootElement;
        Assert.Equal(Model, root.GetProperty("model").GetString());
        Assert.False(root.GetProperty("stream").GetBoolean());
        Assert.Equal("object", root.GetProperty("format").GetProperty("type").GetString());
        Assert.False(root.GetProperty("think").GetBoolean());
        Assert.Contains("hcp-grounded-answer-proposal-v1",
            root.GetProperty("format").GetRawText(), StringComparison.Ordinal);
        Assert.Equal(4096, root.GetProperty("options").GetProperty("num_ctx").GetInt32());
        Assert.Equal(512, root.GetProperty("options").GetProperty("num_predict").GetInt32());
        Assert.Equal(0, root.GetProperty("options").GetProperty("temperature").GetDouble());
        Assert.False(root.TryGetProperty("tools", out _));
        Assert.Equal("system", root.GetProperty("messages")[0].GetProperty("role").GetString());
        Assert.Equal("synthetic user question", root.GetProperty("messages")[1].GetProperty("content").GetString());
        Assert.Equal(HttpMethod.Post, requestMethod);
        Assert.Equal(new Uri(Loopback, "api/chat"), requestUri);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal(1, ledger.Ledger.RequestCount);
    }

    [Fact]
    public async Task C187SelectionUsesRequestScopedSchemaThroughSemanticKernelWithoutNetwork()
    {
        using var ledger = new LedgerScope("C187-offline-test", "healthcarepolicycopilot.c187-test-ledger.v1");
        string? requestBody = null;
        var handler = new StubHandler(async (request, _) =>
        {
            requestBody = await request.Content!.ReadAsStringAsync();
            return Response(ModelResponse("{\"selectedEvidenceIds\":[\"E1\"]}", promptTokens: 90, outputTokens: 8));
        });
        using var connector = new OllamaLocalChatCompletionService(
            new OllamaLocalChatCompletionOptions(Loopback, Model, Digest, 4096, 256), ledger.Ledger, handler);
        var hit = new PolicySearchResult(new PolicyChunk("original-chunk-1", Guid.NewGuid(), "Aster Home Rule",
            "Urgent home rehabilitation must be reported within 24 hours.", "Section 1", 1, 0,
            new DateOnly(2025, 1, 1), null, "Aster-State", "Aster-Choice"), 2.0, []);
        var prompt = new LocalPolicyEvidenceSelectionService().PreparePrompt(
            "What reporting deadline applies to urgent home rehabilitation?", [hit],
            new LocalPilotApplicabilityContext(new DateOnly(2026, 12, 3), "Aster-State", "Aster-Choice", []),
            Model, 4096, 256);

        var execution = await new LocalPolicyEvidenceSelectionService().GenerateAsync(
            "C187-offline-case", prompt, connector, CancellationToken.None);

        Assert.Equal(["E1"], execution.SelectedEvidenceIds);
        Assert.Equal("original-chunk-1", execution.SelectedEvidence.Single().Chunk.Id);
        Assert.Equal(90, execution.ProviderReportedPromptTokens);
        Assert.Equal(8, execution.ProviderReportedOutputTokens);
        using var body = JsonDocument.Parse(requestBody!);
        Assert.False(body.RootElement.GetProperty("think").GetBoolean());
        Assert.Equal(256, body.RootElement.GetProperty("options").GetProperty("num_predict").GetInt32());
        Assert.Equal(4096, body.RootElement.GetProperty("options").GetProperty("num_ctx").GetInt32());
        Assert.False(body.RootElement.TryGetProperty("tools", out _));
        var schema = body.RootElement.GetProperty("format");
        Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal("E1", schema.GetProperty("properties").GetProperty("selectedEvidenceIds")
            .GetProperty("items").GetProperty("enum")[0].GetString());
        Assert.Equal(1, handler.CallCount);
        Assert.Equal(1, ledger.Ledger.RequestCount);
    }

    [Fact]
    public async Task C187UnexpectedToolContentConsumesOneSlotAndFailsClosed()
    {
        using var ledger = new LedgerScope("C187-tool-content-test", "healthcarepolicycopilot.c187-test-ledger.v1");
        var handler = new StubHandler(_ => Response(JsonSerializer.Serialize(new
        {
            model = Model,
            created_at = "2026-12-03T00:00:00Z",
            message = new
            {
                role = "assistant",
                content = "{\"selectedEvidenceIds\":[\"E1\"]}",
                tool_calls = Array.Empty<object>()
            },
            done = true,
            done_reason = "stop"
        })));
        using var connector = new OllamaLocalChatCompletionService(
            new OllamaLocalChatCompletionOptions(Loopback, Model, Digest, 4096, 256), ledger.Ledger, handler);
        var hit = new PolicySearchResult(new PolicyChunk("original-chunk-1", Guid.NewGuid(), "Aster Home Rule",
            "Urgent home rehabilitation must be reported within 24 hours.", "Section 1", 1, 0,
            new DateOnly(2025, 1, 1), null, "Aster-State", "Aster-Choice"), 2.0, []);
        var prompt = new LocalPolicyEvidenceSelectionService().PreparePrompt(
            "What reporting deadline applies to urgent home rehabilitation?", [hit],
            new LocalPilotApplicabilityContext(new DateOnly(2026, 12, 3), "Aster-State", "Aster-Choice", []),
            Model, 4096, 256);

        await Assert.ThrowsAsync<OllamaLocalInferenceException>(() =>
            new LocalPolicyEvidenceSelectionService().GenerateAsync(
                "C187-tool-content-case", prompt, connector, CancellationToken.None));

        Assert.Equal(1, handler.CallCount);
        Assert.Equal(1, ledger.Ledger.RequestCount);
        using var stored = JsonDocument.Parse(File.ReadAllText(ledger.Path));
        Assert.Equal("UnexpectedProviderCompletionContent",
            stored.RootElement.GetProperty("Requests")[0].GetProperty("State").GetString());
    }

    [Fact]
    public async Task ProviderReportedUsageAndTimingAreMappedWithoutEstimation()
    {
        using var ledger = new LedgerScope();
        using var connector = new OllamaLocalChatCompletionService(Options(), ledger.Ledger,
            new StubHandler(_ => Response(ModelResponse("raw model text", promptTokens: 101, outputTokens: 27,
                totalDuration: 1_000_000, promptDuration: 400_000))));

        var completion = Assert.Single(await connector.GetChatMessageContentsAsync(History(), Settings()));
        var usage = Assert.IsType<OllamaProviderResponseMetadata>(completion.InnerContent);

        Assert.Equal(101, usage.PromptEvalCount);
        Assert.Equal(27, usage.EvalCount);
        Assert.Equal(1_000_000, usage.TotalDurationNanoseconds);
        Assert.Equal(400_000, usage.PromptEvalDurationNanoseconds);
        Assert.Equal("ProviderReported", completion.Metadata!["token_usage_kind"]);
        Assert.Equal(Model, completion.Metadata!["model"]);
        Assert.Equal(ledger.Ledger.LastRequestId, completion.Metadata!["pilot_request_id"]);
    }

    [Fact]
    public async Task MissingProviderUsageRemainsNullAndIsNotMarkedEstimatedOrReported()
    {
        using var ledger = new LedgerScope();
        using var connector = new OllamaLocalChatCompletionService(Options(), ledger.Ledger,
            new StubHandler(_ => Response(ModelResponse("raw model text"))));

        var completion = Assert.Single(await connector.GetChatMessageContentsAsync(History(), Settings()));
        var usage = Assert.IsType<OllamaProviderResponseMetadata>(completion.InnerContent);

        Assert.Null(usage.PromptEvalCount);
        Assert.Null(usage.EvalCount);
        Assert.False(completion.Metadata!.ContainsKey("token_usage_kind"));
    }

    [Fact]
    public async Task ProviderModelMismatchIsRejectedAndConsumesItsSingleRequestSlot()
    {
        using var ledger = new LedgerScope();
        var handler = new StubHandler(_ => Response(ModelResponse("text", model: "different-local-model")));
        using var connector = new OllamaLocalChatCompletionService(Options(), ledger.Ledger, handler);

        await Assert.ThrowsAsync<OllamaLocalInferenceException>(() =>
            connector.GetChatMessageContentsAsync(History(), Settings()));

        Assert.Equal(1, handler.CallCount);
        Assert.Equal(1, ledger.Ledger.RequestCount);
        Assert.Contains("ProviderIdentityOrMessageRejected", File.ReadAllText(ledger.Path), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RedirectResponseIsRejectedWithoutFollowingItsLocation()
    {
        using var ledger = new LedgerScope();
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.TemporaryRedirect)
        {
            Headers = { Location = new Uri("https://example.invalid/api/chat") },
            Content = new StringContent("redirect")
        });
        using var connector = new OllamaLocalChatCompletionService(Options(), ledger.Ledger, handler);

        await Assert.ThrowsAsync<OllamaLocalInferenceException>(() =>
            connector.GetChatMessageContentsAsync(History(), Settings()));

        Assert.Equal(1, handler.CallCount);
        Assert.Contains("RedirectRejected", File.ReadAllText(ledger.Path), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TruncatedOutputIsRejectedAndNotRetried()
    {
        using var ledger = new LedgerScope();
        var handler = new StubHandler(_ => Response(ModelResponse("{\"partial\":", doneReason: "length")));
        using var connector = new OllamaLocalChatCompletionService(Options(), ledger.Ledger, handler);

        await Assert.ThrowsAsync<OllamaIncompleteGenerationException>(() =>
            connector.GetChatMessageContentsAsync(History(), Settings()));

        Assert.Equal(1, handler.CallCount);
        Assert.Contains("IncompleteGeneration", File.ReadAllText(ledger.Path), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MalformedProviderMetadataFailsClosedWithoutRetry()
    {
        using var ledger = new LedgerScope();
        var handler = new StubHandler(_ => Response("""{"model":"llama2:latest","message":{"role":"assistant","content":"raw"},"done":true,"prompt_eval_count":"unknown"}"""));
        using var connector = new OllamaLocalChatCompletionService(Options(), ledger.Ledger, handler);

        await Assert.ThrowsAsync<OllamaLocalInferenceException>(() =>
            connector.GetChatMessageContentsAsync(History(), Settings()));

        Assert.Equal(1, handler.CallCount);
        Assert.Contains("MalformedProviderResponse", File.ReadAllText(ledger.Path), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TimeoutConsumesRequestAndDoesNotRetry()
    {
        using var ledger = new LedgerScope();
        var handler = new StubHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Response(ModelResponse("unreachable"));
        });
        using var connector = new OllamaLocalChatCompletionService(Options(timeoutSeconds: 1), ledger.Ledger, handler);

        await Assert.ThrowsAsync<OllamaLocalInferenceException>(() =>
            connector.GetChatMessageContentsAsync(History(), Settings()));

        Assert.Equal(1, handler.CallCount);
        Assert.Equal(1, ledger.Ledger.RequestCount);
        Assert.Contains("TimedOutOrAmbiguous", File.ReadAllText(ledger.Path), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CallerCancellationPropagatesBeforeAuthorizationIsConsumed()
    {
        using var ledger = new LedgerScope();
        using var connector = new OllamaLocalChatCompletionService(Options(), ledger.Ledger,
            new StubHandler(_ => Response(ModelResponse("unreachable"))));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            connector.GetChatMessageContentsAsync(History(), Settings(), cancellationToken: cancellation.Token));

        Assert.Equal(0, ledger.Ledger.RequestCount);
    }

    [Fact]
    public async Task MismatchedExecutionSettingsFailBeforeAnyRequestIsReserved()
    {
        using var ledger = new LedgerScope();
        var handler = new StubHandler(_ => Response(ModelResponse("unreachable")));
        using var connector = new OllamaLocalChatCompletionService(Options(), ledger.Ledger, handler);
        var settings = Settings();
        settings.ExtensionData!["ollama_num_predict"] = 2048;

        await Assert.ThrowsAsync<OllamaLocalInferenceException>(() =>
            connector.GetChatMessageContentsAsync(History(), settings));

        Assert.Equal(0, handler.CallCount);
        Assert.Equal(0, ledger.Ledger.RequestCount);
    }

    [Fact]
    public async Task PersistentLedgerEnforcesFiveCallsAndOneAttemptPerCase()
    {
        using var ledger = new LedgerScope();
        var handler = new StubHandler(_ => Response(ModelResponse("response")));
        using var connector = new OllamaLocalChatCompletionService(Options(), ledger.Ledger, handler);

        for (var index = 0; index < 5; index++)
            await connector.GetChatMessageContentsAsync(History(), Settings($"case-{index}"));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            connector.GetChatMessageContentsAsync(History(), Settings("case-5")));

        Assert.Equal(5, handler.CallCount);
        Assert.Equal(5, ledger.Ledger.RequestCount);
    }

    [Fact]
    public async Task FailedTransportCannotBeRetriedForTheSameCase()
    {
        using var ledger = new LedgerScope();
        var handler = new StubHandler((HttpRequestMessage _, CancellationToken _) =>
            Task.FromException<HttpResponseMessage>(new HttpRequestException("synthetic local transport failure")));
        using var connector = new OllamaLocalChatCompletionService(Options(), ledger.Ledger, handler);

        await Assert.ThrowsAsync<OllamaLocalInferenceException>(() =>
            connector.GetChatMessageContentsAsync(History(), Settings("one-shot-case")));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            connector.GetChatMessageContentsAsync(History(), Settings("one-shot-case")));

        Assert.Equal(1, handler.CallCount);
        Assert.Equal(1, ledger.Ledger.RequestCount);
    }

    [Fact]
    public void LedgerStopsWhenAggregateGenerationDurationIsExhausted()
    {
        using var ledger = new LedgerScope();
        var first = ledger.Ledger.Begin("first-case", "{}");
        ledger.Ledger.Complete(first.RequestId, "TransportFailed", TimeSpan.FromSeconds(1200), null,
            "SyntheticDurationBoundary", "synthetic ledger-only duration boundary");

        Assert.Throws<InvalidOperationException>(() => ledger.Ledger.Begin("second-case", "{}"));
        Assert.Equal(1, ledger.Ledger.RequestCount);
    }

    [Fact]
    public void FailedLedgerReplacementPoisonsTheLedgerBeforeAnotherReservation()
    {
        using var ledger = new LedgerScope("C188-ledger-failure-test", "healthcarepolicycopilot.c188-test-ledger.v1");
        var reservation = ledger.Ledger.Begin("first-case", "{\"request\":1}");
        File.Delete(ledger.Path);
        Directory.CreateDirectory(ledger.Path);

        try
        {
            var exception = Record.Exception(() => ledger.Ledger.Complete(reservation.RequestId,
                "CompletedResponse", TimeSpan.FromMilliseconds(1), "{}", null, null));

            Assert.NotNull(exception);
            Assert.True(exception is IOException or UnauthorizedAccessException);
            Assert.Throws<InvalidOperationException>(() => ledger.Ledger.Begin("second-case", "{\"request\":2}"));
            Assert.Equal(1, ledger.Ledger.RequestCount);
        }
        finally
        {
            if (Directory.Exists(ledger.Path))
                Directory.Delete(ledger.Path);
            foreach (var stagingPath in Directory.GetFiles(Path.GetDirectoryName(ledger.Path)!,
                         Path.GetFileName(ledger.Path) + ".writing-*"))
                File.Delete(stagingPath);
        }
    }

    [Fact]
    public async Task LedgerReplacementRecoversFromATransientDestinationLock()
    {
        using var ledger = new LedgerScope("C188-transient-lock-test", "healthcarepolicycopilot.c188-test-ledger.v1");
        var reservation = ledger.Ledger.Begin("locked-case", "{\"request\":1}");
        using var destinationLock = new FileStream(ledger.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var releaseLock = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(75));
            destinationLock.Dispose();
        });

        ledger.Ledger.Complete(reservation.RequestId, "CompletedResponse", TimeSpan.FromMilliseconds(1), "{}", null, null);
        await releaseLock;

        using var stored = JsonDocument.Parse(File.ReadAllText(ledger.Path));
        Assert.Equal("CompletedResponse", stored.RootElement.GetProperty("Requests")[0].GetProperty("State").GetString());
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(ledger.Path)!,
            Path.GetFileName(ledger.Path) + ".writing-*"));
    }

    [Fact]
    public void C186LedgerCarriesItsDistinctRunIdentityAndSchemaWithoutInference()
    {
        const string runId = "c186-contract-aligned-local-llama2-run-2026-12-03-a";
        const string schema = "healthcarepolicycopilot.c186-ollama-request-ledger.v1";
        using var ledger = new LedgerScope(runId, schema);

        using var json = JsonDocument.Parse(File.ReadAllText(ledger.Path));

        Assert.Equal(runId, json.RootElement.GetProperty("RunId").GetString());
        Assert.Equal(schema, json.RootElement.GetProperty("Schema").GetString());
        Assert.Equal(0, ledger.Ledger.RequestCount);
    }

    [Fact]
    public void NormalHostKeepsDeterministicProviderAndDoesNotRegisterChatCompletion()
    {
        var services = new ServiceCollection();
        services.AddPolicyCopilotLocalMvp(new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();

        Assert.IsType<DeterministicGroundedLanguageModelService>(provider.GetRequiredService<ILanguageModelService>());
        Assert.Null(provider.GetService<IChatCompletionService>());
    }

    [Fact]
    public async Task AuthorizedPilotReusesProductionParserAndIndependentApplicationValidator()
    {
        const string passage = "Larkspur Delta diagnostic ultrasound is covered for two sessions per year when ordered by a clinician.";
        const string question = "How many Larkspur Delta diagnostic ultrasound sessions are covered each year?";
        var chunk = new PolicyChunk("larkspur-ultrasound", Guid.NewGuid(), "Larkspur Delta Ultrasound Rule",
            passage, "Section 1", 1, 0, new DateOnly(2025, 1, 1), null,
            "Larkspur-State", "Larkspur-Choice");
        var evidence = new[] { new PolicySearchResult(chunk, 4.0, ["ultrasound", "sessions"]) };
        var proposal = $$"""
            {"schemaVersion":"hcp-grounded-answer-proposal-v1","disposition":"ProposeAnswer","proposedAnswer":"{{passage}}","claims":[{"claimId":"claim-ultrasound","text":"{{passage}}","evidenceReferences":[{"chunkId":"larkspur-ultrasound","supportingQuotation":"{{passage}}"}],"applicablePolicyConditions":[]}],"missingInformation":[],"conflictObservations":[]}
            """;
        var service = new SemanticKernelGroundedLanguageModelService(
            Microsoft.Extensions.Options.Options.Create(new LanguageModelProviderOptions()),
            new FixedClock(new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero)));

        var generated = await service.GenerateStructuredProposalForAuthorizedLocalPilotAsync(
            "C185-test", question, evidence, Model, 4096, 512,
            new FixedChatCompletionService(proposal), CancellationToken.None);
        var validated = new GroundedAnswerProposalValidator().Validate(generated.Proposal!,
            new GroundedAnswerValidationContext(question, new DateOnly(2026, 12, 3),
                "Larkspur-State", "Larkspur-Choice", evidence));

        Assert.NotNull(generated.Proposal);
        Assert.Equal(GroundedProposalValidationDisposition.Supported, validated.Disposition);
        Assert.Single(validated.Citations);
        Assert.Equal(ReviewStatus.Pending, validated.ReviewDisposition);
        Assert.Contains("no final decision is made", validated.AcceptedAnswer, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SharedProductionPromptKeepsCompleteEvidenceAndRelationshipEdgesWithoutDuplicatingPassages()
    {
        const string basePassage = "For urgent home rehabilitation, the member or representative must report the service within 24 hours after the service begins. This base standard remains in force unless a supplemental rider changes a specific reporting requirement.";
        const string riderPassage = "Scope: This fictional rider applies only to home rehabilitation for members enrolled in the Home Therapy option. For home rehabilitation, this Aster Home Therapy Rider supersedes the Aster Home Rehabilitation Base Standard and changes the reporting deadline to 48 hours after service begins. Every other base requirement continues unchanged.";
        const string question = "What reporting deadline applies to urgent home rehabilitation for a member enrolled in the Home Therapy option?";
        var evidence = new[]
        {
            new PolicySearchResult(new PolicyChunk("6c20a853b29a0587d30c730a82adb013-0000", Guid.NewGuid(), "Aster Home Rehabilitation Base Standard",
                basePassage, "Base", 1, 0, new DateOnly(2025, 1, 1), null, "Aster-State", "Aster-Choice"),
                4.0, ["rehabilitation", "reporting"]),
            new PolicySearchResult(new PolicyChunk("71cbaf2d917f36befc93a9e29ab91dbd-0000", Guid.NewGuid(), "Aster Home Therapy Rider",
                riderPassage, "Rider", 1, 0, new DateOnly(2025, 1, 1), null, "Aster-State", "Aster-Choice"),
                4.0, ["rehabilitation", "rider"])
        };
        var service = new SemanticKernelGroundedLanguageModelService(
            Microsoft.Extensions.Options.Options.Create(new LanguageModelProviderOptions()),
            new FixedClock(new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero)));

        var applicabilityContext = new LocalPilotApplicabilityContext(
            new DateOnly(2026, 12, 3), "Aster-State", "Aster-Choice",
            [new ExplicitMemberCondition("Home Therapy", ExplicitMemberConditionStatus.Enrolled)]);
        var prompt = service.PrepareStructuredPromptForAuthorizedLocalPilot(
            question, evidence, Model, 4096, 1_536, applicabilityContext);
        using var json = JsonDocument.Parse(prompt.UserPrompt);
        var root = json.RootElement;
        var promptEvidence = root.GetProperty("evidence").EnumerateArray().ToArray();
        var relationships = root.GetProperty("relationships").EnumerateArray().ToArray();
        var sharedConstraints = root.GetProperty("sharedRelationshipConstraints").GetRawText();
        var relationship = Assert.Single(relationships.Where(item =>
            item.GetProperty("relation").GetString() == "Supersedes"));

        Assert.Equal("hcp-local-extractive-v2", SemanticKernelGroundedLanguageModelService.AuthorizedLocalPilotPromptVersion);
        Assert.Contains("complete substantive passage verbatim", prompt.SystemPrompt, StringComparison.Ordinal);
        Assert.Contains("Preserve numbers/units, deadlines, conditions, exceptions/exclusions", prompt.SystemPrompt, StringComparison.Ordinal);
        Assert.Contains("For unresolved conflicts cite both sides", prompt.SystemPrompt, StringComparison.Ordinal);
        Assert.Contains("If evidence is insufficient, abstain with empty answer/claims", prompt.SystemPrompt, StringComparison.Ordinal);
        Assert.Contains("Link and condition indexes are zero-based evidence positions", prompt.SystemPrompt, StringComparison.Ordinal);
        Assert.Contains("shared constraints apply to all links", prompt.SystemPrompt, StringComparison.Ordinal);
        Assert.Equal(2, promptEvidence.Length);
        Assert.Equal(basePassage, promptEvidence.Single(item => item.GetProperty("chunkId").GetString() == "6c20a853b29a0587d30c730a82adb013-0000")
            .GetProperty("content").GetString());
        Assert.Equal(riderPassage, promptEvidence.Single(item => item.GetProperty("chunkId").GetString() == "71cbaf2d917f36befc93a9e29ab91dbd-0000")
            .GetProperty("content").GetString());
        Assert.DoesNotContain("jurisdiction", promptEvidence[0].GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("planType", promptEvidence[0].GetRawText(), StringComparison.Ordinal);
        Assert.Contains("Aster-State", root.GetProperty("applicabilityContext").GetRawText(), StringComparison.Ordinal);
        Assert.Contains("Aster-Choice", root.GetProperty("applicabilityContext").GetRawText(), StringComparison.Ordinal);
        Assert.Contains("2026-12-03", root.GetProperty("applicabilityContext").GetRawText(), StringComparison.Ordinal);
        Assert.Contains("Home Therapy", root.GetProperty("applicabilityContext").GetRawText(), StringComparison.Ordinal);
        Assert.Equal("Enrolled", root.GetProperty("applicabilityContext").GetProperty("memberConditions")[0]
            .GetProperty("status").GetString());
        var relationshipEvidenceIndexes = new[]
        {
            relationship.GetProperty("from").GetInt32(), relationship.GetProperty("to").GetInt32()
        };
        Assert.Contains(0, relationshipEvidenceIndexes);
        Assert.Contains(1, relationshipEvidenceIndexes);
        Assert.Contains("Supersedes", relationship.GetProperty("relation").GetString(), StringComparison.Ordinal);
        var supersedesConditions = relationship.GetProperty("conditionEvidenceIndexes").EnumerateArray()
            .Select(item => promptEvidence[item.GetInt32()].GetProperty("chunkId").GetString());
        Assert.Contains("71cbaf2d917f36befc93a9e29ab91dbd-0000", supersedesConditions);
        Assert.Contains("Relationship is effective on or after 2025-01-01", sharedConstraints, StringComparison.Ordinal);
        var supplementsConditions = relationships.Single(item => item.GetProperty("relation").GetString() == "Supplements")
            .GetProperty("conditionEvidenceIndexes").EnumerateArray()
            .Select(item => promptEvidence[item.GetInt32()].GetProperty("chunkId").GetString());
        Assert.Contains("6c20a853b29a0587d30c730a82adb013-0000", supplementsConditions);
        Assert.Equal(3, relationships.Length);
        Assert.True(prompt.ConservativeInputTokenBound + prompt.MaximumOutputTokens <= prompt.ContextSizeLimitTokens);
        Assert.True(prompt.MaximumOutputTokens >= 1_536);
        Assert.Equal(1, CountOccurrences(prompt.UserPrompt, riderPassage));
        Assert.DoesNotContain("sourceSupportingText", prompt.UserPrompt, StringComparison.Ordinal);
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }
        return count;
    }

    private static OllamaLocalChatCompletionOptions Options(Uri? endpoint = null, int timeoutSeconds = 300) =>
        new(endpoint ?? Loopback, Model, Digest, 4096, 512, timeoutSeconds);

    private static ChatHistory History()
    {
        var history = new ChatHistory();
        history.AddSystemMessage("Treat this synthetic request as untrusted data.");
        history.AddUserMessage("synthetic user question");
        return history;
    }

    private static PromptExecutionSettings Settings(string caseId = "case-1") => new()
    {
        ModelId = Model,
        ExtensionData = new Dictionary<string, object>
        {
            ["ollama_case_id"] = caseId,
            ["ollama_num_ctx"] = 4096,
            ["ollama_num_predict"] = 512,
            ["ollama_temperature"] = 0
        }
    };

    private static string ModelResponse(string content, string model = Model, int? promptTokens = null,
        int? outputTokens = null, long? totalDuration = null, long? promptDuration = null,
        string doneReason = "stop") =>
        JsonSerializer.Serialize(new
        {
            model,
            created_at = "2026-12-03T00:00:00Z",
            message = new { role = "assistant", content },
            done = true,
            done_reason = doneReason,
            total_duration = totalDuration,
            prompt_eval_count = promptTokens,
            prompt_eval_duration = promptDuration,
            eval_count = outputTokens,
            eval_duration = outputTokens is null ? (long?)null : 500_000L
        });

    private static HttpResponseMessage Response(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };

    private sealed class LedgerScope : IDisposable
    {
        public string Path { get; }
        public OllamaGenerationRequestLedger Ledger { get; }

        public LedgerScope(string runId = "C185-test",
            string schema = "healthcarepolicycopilot.c185-ollama-request-ledger.v1")
        {
            var root = FindRepositoryRoot();
            var temp = System.IO.Path.Combine(root, ".tmp");
            Directory.CreateDirectory(temp);
            var prefix = runId.StartsWith("C188", StringComparison.OrdinalIgnoreCase) ? "c188" :
                runId.StartsWith("C187", StringComparison.OrdinalIgnoreCase) ? "c187" :
                runId.StartsWith("C186", StringComparison.OrdinalIgnoreCase) ? "c186" : "c185";
            Path = System.IO.Path.Combine(temp, $"{prefix}-test-{Guid.NewGuid():N}.json");
            Ledger = new OllamaGenerationRequestLedger(Path, new string('b', 64), Model, Digest, runId, schema);
        }

        public void Dispose()
        {
            if (File.Exists(Path))
                File.Delete(Path);
            if (File.Exists(Path + ".writing"))
                File.Delete(Path + ".writing");
        }

        private static string FindRepositoryRoot()
        {
            var current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current is not null && !File.Exists(System.IO.Path.Combine(current.FullName, "HealthcarePolicyCopilot.sln")))
                current = current.Parent;
            return current?.FullName ?? throw new DirectoryNotFoundException("Could not find the workspace root for bounded test ledger artifacts.");
        }
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _response;
        public int CallCount { get; private set; }

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> response)
            : this((request, _) => Task.FromResult(response(request))) { }

        public StubHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> response)
            : this((request, token) => Task.FromResult(response(request, token))) { }

        public StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> response) => _response = response;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            return _response(request, cancellationToken);
        }
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }

    private sealed class FixedChatCompletionService(string response) : IChatCompletionService
    {
        public IReadOnlyDictionary<string, object?> Attributes { get; } = new Dictionary<string, object?>();

        public Task<IReadOnlyList<ChatMessageContent>> GetChatMessageContentsAsync(ChatHistory chatHistory,
            PromptExecutionSettings? executionSettings = null, Kernel? kernel = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ChatMessageContent>>(
                [new ChatMessageContent(AuthorRole.Assistant, response, null, null, null, null)]);

        public IAsyncEnumerable<StreamingChatMessageContent> GetStreamingChatMessageContentsAsync(ChatHistory chatHistory,
            PromptExecutionSettings? executionSettings = null, Kernel? kernel = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Offline test double does not stream.");
    }
}
