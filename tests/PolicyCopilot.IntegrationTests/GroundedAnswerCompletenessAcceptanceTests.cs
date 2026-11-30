using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Domain.Models;
using PolicyCopilot.Infrastructure.InMemory;

namespace PolicyCopilot.IntegrationTests;

public sealed class GroundedAnswerCompletenessAcceptanceTests
{
    [Fact]
    public async Task PinnedEvaluationCompletesQ10WithoutWeakeningReviewSafeguards()
    {
        using var factory = new EvaluationApiFactory();
        using var client = factory.CreateClient();
        using var response = await client.PostAsync("/api/evaluations/run", content: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var run = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        var root = run.RootElement;
        var q10 = Find(root, "q10");
        var summary = root.GetProperty("summary");
        var metrics = summary.GetProperty("metrics");
        var answer = q10.GetProperty("actualAnswer").GetString()!;
        var diagnostic = JsonSerializer.Serialize(new
        {
            answer,
            q10Passed = q10.GetProperty("passed"),
            retrievedChunks = q10.GetProperty("retrievedChunks"),
            actualCitations = q10.GetProperty("actualCitations"),
            reviewStatus = q10.GetProperty("reviewStatus"),
            humanReviewRequired = q10.GetProperty("humanReviewRequired"),
            metrics,
        }, new JsonSerializerOptions { WriteIndented = true });

        Assert.True(q10.GetProperty("passed").GetBoolean(), diagnostic);
        Assert.Contains("recommendations are drafts", answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "qualified human Reviewer or Administrator",
            answer,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            q10.GetProperty("actualCitations").EnumerateArray(),
            citation => citation.GetString() == "MRI Medical Necessity Policy");
        Assert.Equal("Pending", q10.GetProperty("reviewStatus").GetString());
        Assert.True(q10.GetProperty("humanReviewRequired").GetBoolean());
        AssertMetric(metrics, "evidenceAccuracy", 2, 2);
        AssertMetric(metrics, "noAnswerAccuracy", 4, 4);
        AssertMetric(metrics, "overallPassRate", 6, 6);
        AssertMetric(metrics, "citationCorrectness", 2, 2);
        AssertMetric(metrics, "retrievalHitRate", 2, 2);
        AssertMetric(metrics, "recallAt5", 2, 2);
    }

    [Fact]
    public async Task GenericQuestionRetainsLaterRelevantFactsFromTheSameEvidence()
    {
        const string question = "What must happen before a decision and what must be recorded?";
        const string content =
            "This is a synthetic policy summary. " +
            "A prior review is required before a final decision. " +
            "The decision maker must record the applicable rationale.";
        var chunk = new PolicyChunk(
            "synthetic-completeness",
            Guid.Parse("00000000-0000-0000-0000-000000000163"),
            "Synthetic Review Policy",
            content,
            "Review Requirements",
            1,
            0,
            null,
            null,
            "US",
            "Commercial");
        var service = new DeterministicGroundedLanguageModelService(
            Options.Create(new LocalRagOptions { MinimumRelevanceScore = 2.0 }));

        var result = await service.GenerateGroundedResponseAsync(
            question,
            [new PolicySearchResult(chunk, 9.0, ["review", "decision"])],
            CancellationToken.None);

        Assert.True(result.SufficientEvidence);
        Assert.Contains("A prior review is required before a final decision", result.Answer);
        Assert.Contains("The decision maker must record the applicable rationale", result.Answer);
        Assert.Equal(["synthetic-completeness"], result.CitationChunkIds);
    }

    [Fact]
    public async Task MissingUsableEvidenceStillRefusesWithoutCitations()
    {
        var service = new DeterministicGroundedLanguageModelService(
            Options.Create(new LocalRagOptions { MinimumRelevanceScore = 2.0 }));

        var result = await service.GenerateGroundedResponseAsync(
            "What final decision does the policy support?",
            [],
            CancellationToken.None);

        Assert.False(result.SufficientEvidence);
        Assert.Equal(DeterministicGroundedLanguageModelService.Refusal, result.Answer);
        Assert.Empty(result.CitationChunkIds);
    }

    private static JsonElement Find(JsonElement root, string id) =>
        root.GetProperty("results").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == id);

    private static void AssertMetric(JsonElement metrics, string name, int numerator, int denominator)
    {
        var metric = metrics.GetProperty(name);
        Assert.Equal(numerator, metric.GetProperty("numerator").GetInt32());
        Assert.Equal(denominator, metric.GetProperty("denominator").GetInt32());
    }

    private sealed class EvaluationApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) =>
            builder.UseEnvironment("Development");
    }
}
