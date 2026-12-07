using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.IO;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Infrastructure.SemanticKernel;

namespace PolicyCopilot.IntegrationTests;

public sealed class SemanticKernelProviderIsolationTests
{
    [Fact]
    public async Task ConfiguredSemanticKernelDoesNotChangeV1OrV2EvaluationProvider()
    {
        using var factory = new SemanticKernelApiFactory();
        using var client = factory.CreateClient();
        Assert.IsType<SemanticKernelGroundedLanguageModelService>(
            factory.Services.GetRequiredService<ILanguageModelService>());

        using var v1Response = await client.PostAsync("/api/evaluations/run", content: null);
        using var v2Response = await client.PostAsync("/api/evaluations/run?version=v2", content: null);
        Assert.Equal(HttpStatusCode.OK, v1Response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, v2Response.StatusCode);
        using var v1 = JsonDocument.Parse(await ReadAndRetainEvaluationAsync(v1Response, "v1-response.json"));
        using var v2 = JsonDocument.Parse(await ReadAndRetainEvaluationAsync(v2Response, "v2-response.json"));

        foreach (var result in new[] { v1.RootElement, v2.RootElement })
        {
            var providers = result.GetProperty("providers");
            Assert.Equal("SemanticKernel", providers.GetProperty("configured").GetString());
            Assert.Equal("Deterministic", providers.GetProperty("evaluationExecution").GetString());
            Assert.All(result.GetProperty("results").EnumerateArray(), item =>
            {
                Assert.Equal("SemanticKernel", item.GetProperty("configuredProvider").GetString());
                Assert.Equal("Deterministic", item.GetProperty("executionProvider").GetString());
            });
        }

        Assert.Equal(6, v1.RootElement.GetProperty("summary").GetProperty("scoredCases").GetInt32());
        Assert.Equal(10, v2.RootElement.GetProperty("summary").GetProperty("scoredCases").GetInt32());
    }

    private static async Task<string> ReadAndRetainEvaluationAsync(HttpResponseMessage response, string fileName)
    {
        var body = await response.Content.ReadAsStringAsync();
        var evidenceDirectory = Environment.GetEnvironmentVariable("HCP182_EVALUATION_EVIDENCE_DIRECTORY");
        if (!string.IsNullOrWhiteSpace(evidenceDirectory))
        {
            Directory.CreateDirectory(evidenceDirectory);
            await File.WriteAllTextAsync(Path.Combine(evidenceDirectory, fileName), body);
        }
        return body;
    }

    [Fact]
    public async Task SemanticKernelApplicationQuestionFailsClosedWithoutLiveInference()
    {
        using var factory = new SemanticKernelApiFactory();
        using var client = factory.CreateClient();

        using var statusResponse = await client.GetAsync("/api/system/status");
        Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
        using var status = JsonDocument.Parse(await statusResponse.Content.ReadAsStringAsync());
        Assert.Equal("SemanticKernel", status.RootElement.GetProperty("configuredAiProvider").GetString());
        Assert.Equal("NotExecuted", status.RootElement.GetProperty("lastExecutionAiProvider").GetString());

        using var questionResponse = await client.PostAsJsonAsync("/api/questions", new
        {
            question = "What does this synthetic policy say?",
            userId = "synthetic-test-user",
            correlationId = "semantic-kernel-offline-test",
            jurisdiction = "US",
            planType = "Commercial"
        });

        var questionBody = await questionResponse.Content.ReadAsStringAsync();
        Assert.True(questionResponse.StatusCode == HttpStatusCode.ServiceUnavailable,
            $"Expected fail-closed HTTP 503; received {(int)questionResponse.StatusCode}: {questionBody}");
        using var error = JsonDocument.Parse(questionBody);
        Assert.Equal("Experimental language-model provider is unavailable.", error.RootElement.GetProperty("title").GetString());
        Assert.DoesNotContain("synthetic-test-user", error.RootElement.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task NormalQuestionEndpointNeverReturnsAnUnvalidatedStructuredProposal()
    {
        using var factory = new SemanticKernelApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/questions", new
        {
            question = "What does this synthetic policy say?",
            userId = "synthetic-test-user",
            correlationId = "semantic-kernel-proposal-boundary",
            jurisdiction = "US",
            planType = "Commercial"
        });
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.DoesNotContain("proposedAnswer", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("claims", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("The supplied policies require documentation", body, StringComparison.Ordinal);
    }

    private sealed class SemanticKernelApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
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
                }));
        }
    }
}
