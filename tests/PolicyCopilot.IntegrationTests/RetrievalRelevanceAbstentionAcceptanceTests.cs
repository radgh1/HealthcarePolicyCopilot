using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Domain.Models;
using PolicyCopilot.Infrastructure.InMemory;

namespace PolicyCopilot.IntegrationTests;

public sealed class RetrievalRelevanceAbstentionAcceptanceTests
{
    private const string Refusal = "The indexed policy documents do not contain sufficient evidence to answer this question.";
    private const string Q7 = "Is the retired imaging waiver still valid for current claims?";
    private static readonly DateTimeOffset EvaluationClock = new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Q7_RetiredWaiverWithoutEvidence_IsRefusedWithoutCitations()
    {
        using var factory = new EvaluationApiFactory();
        using var client = factory.CreateClient();
        using var run = await RunAllAsync(client);
        var result = Find(run.RootElement, "q7");
        var diagnostic = JsonSerializer.Serialize(new
        {
            sufficientEvidence = result.GetProperty("sufficientEvidence"),
            actualAnswer = result.GetProperty("actualAnswer"),
            retrievedChunks = result.GetProperty("retrievedChunks"),
            actualCitationDetails = result.GetProperty("actualCitationDetails"),
            modelCitationChunkIds = result.GetProperty("modelCitationChunkIds"),
        }, new JsonSerializerOptions { WriteIndented = true });

        Assert.False(
            result.GetProperty("sufficientEvidence").GetBoolean(),
            $"q7 has no labeled evidence and must abstain. Actual pipeline evidence: {diagnostic}");
        Assert.Empty(result.GetProperty("actualCitationDetails").EnumerateArray());
        Assert.Empty(result.GetProperty("modelCitationChunkIds").EnumerateArray());
        Assert.Equal(Refusal, result.GetProperty("actualAnswer").GetString());
    }

    [Fact]
    public async Task PinnedEvaluationMeetsTheNoAnswerAndOverallPassTargets()
    {
        using var factory = new EvaluationApiFactory();
        using var client = factory.CreateClient();
        using var run = await RunAllAsync(client);
        var summary = run.RootElement.GetProperty("summary");
        var noAnswer = summary.GetProperty("metrics").GetProperty("noAnswerAccuracy");
        var overall = summary.GetProperty("metrics").GetProperty("overallPassRate");
        var caseSummary = run.RootElement.GetProperty("results").EnumerateArray()
            .Select(result => new
            {
                id = result.GetProperty("id"),
                scored = result.GetProperty("scored"),
                passed = result.GetProperty("passed"),
                sufficientEvidence = result.GetProperty("sufficientEvidence"),
            }).ToArray();
        var diagnostic = JsonSerializer.Serialize(new
        {
            metrics = summary.GetProperty("metrics"),
            noAnswerAccuracy = noAnswer,
            overallPassRate = overall,
            cases = caseSummary,
        }, new JsonSerializerOptions { WriteIndented = true });

        Assert.Equal(4, noAnswer.GetProperty("denominator").GetInt32());
        Assert.True(noAnswer.GetProperty("numerator").GetInt32() == 4, diagnostic);
        Assert.Equal(6, overall.GetProperty("denominator").GetInt32());
        Assert.True(overall.GetProperty("numerator").GetInt32() >= 5, diagnostic);
    }

    [Theory]
    [InlineData("q2")]
    [InlineData("q5")]
    [InlineData("q6")]
    public async Task ExistingNoAnswerCasesRemainRefused(string caseId)
    {
        using var factory = new EvaluationApiFactory();
        using var client = factory.CreateClient();
        using var run = await RunAllAsync(client);
        var result = Find(run.RootElement, caseId);

        Assert.True(result.GetProperty("passed").GetBoolean(), $"{caseId} regressed: {Describe(result)}");
        Assert.False(result.GetProperty("sufficientEvidence").GetBoolean(), $"{caseId} must be refused.");
        Assert.Empty(result.GetProperty("actualCitationDetails").EnumerateArray());
        Assert.Equal(Refusal, result.GetProperty("actualAnswer").GetString());
    }

    [Fact]
    public async Task RelevantQ1AndQ10PassagesRemainAvailableWithCitationAndReviewGuards()
    {
        using var factory = new EvaluationApiFactory();
        using var client = factory.CreateClient();
        using var run = await RunAllAsync(client);
        var q1 = Find(run.RootElement, "q1");
        var q10 = Find(run.RootElement, "q10");

        Assert.True(q1.GetProperty("passed").GetBoolean(), $"q1 regressed: {Describe(q1)}");
        Assert.True(q1.GetProperty("sufficientEvidence").GetBoolean());
        Assert.Contains(q1.GetProperty("actualCitations").EnumerateArray(),
            citation => citation.GetString() == "MRI Medical Necessity Policy");
        Assert.Contains(q1.GetProperty("retrievedChunks").EnumerateArray(), chunk =>
            chunk.GetProperty("content").GetString()!.Contains(
                "at least six weeks of documented conservative treatment", StringComparison.OrdinalIgnoreCase));

        Assert.True(q10.GetProperty("sufficientEvidence").GetBoolean(), $"q10 was incorrectly refused: {Describe(q10)}");
        Assert.Contains(q10.GetProperty("retrievedChunks").EnumerateArray(), chunk =>
            chunk.GetProperty("content").GetString()!.Contains(
                "All authorization recommendations are drafts", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(q10.GetProperty("actualCitations").EnumerateArray(),
            citation => citation.GetString() == "MRI Medical Necessity Policy");
        Assert.Equal("Pending", q10.GetProperty("reviewStatus").GetString());
        Assert.True(q10.GetProperty("humanReviewRequired").GetBoolean());
    }

    [Fact]
    public async Task OverlappingMetadataVocabularyAloneDoesNotEstablishAnswerability()
    {
        const string metadataOnly =
            "The retired imaging labels are listed in a catalog used for maintenance. " +
            "This note is metadata, not a policy rule.";
        var chunk = Chunk(
            "metadata-only",
            Guid.Parse("00000000-0000-0000-0000-000000000011"),
            "Claims Search Metadata",
            metadataOnly,
            "Index Labels",
            0);
        var (results, response) = await SearchAndAnswerAsync(Q7, [chunk]);

        Assert.False(
            response.SufficientEvidence,
            $"overlapping metadata terms are not policy evidence; score={results.FirstOrDefault()?.Score}, " +
            $"matched={string.Join(',', results.FirstOrDefault()?.MatchedTerms ?? [])}, answer={response.Answer}");
        Assert.Empty(response.CitationChunkIds);
        Assert.Equal(Refusal, response.Answer);
    }

    [Fact]
    public async Task RelevantSyntheticPolicyEvidenceRemainsAnswerable()
    {
        const string question = "Does the current imaging waiver remain valid for commercial claims?";
        var chunk = Chunk(
            "relevant-policy",
            Guid.Parse("00000000-0000-0000-0000-000000000012"),
            "Imaging Waiver Policy",
            "The current imaging waiver remains valid for commercial claims only when the claim is received within 30 days after service.",
            "Validity",
            0);
        var (results, response) = await SearchAndAnswerAsync(question, [chunk]);

        Assert.NotEmpty(results);
        Assert.True(response.SufficientEvidence);
        Assert.Equal(["relevant-policy"], response.CitationChunkIds);
    }

    [Fact]
    public async Task JurisdictionPlanAndEffectiveAndExpirationDateFiltersRemainEnforced()
    {
        const string question = "What current MRI authorization requires documented conservative treatment?";
        const string content = "Current MRI authorization requires documented conservative treatment.";
        var chunks = new[]
        {
            Chunk("eligible", Guid.Parse("00000000-0000-0000-0000-000000000021"), "MRI Policy", content, "Coverage", 0,
                jurisdiction: "US", planType: "Commercial", effective: new DateOnly(2026, 1, 1)),
            Chunk("wrong-jurisdiction", Guid.Parse("00000000-0000-0000-0000-000000000022"), "MRI Policy", content, "Coverage", 0,
                jurisdiction: "CA", planType: "Commercial", effective: new DateOnly(2026, 1, 1)),
            Chunk("wrong-plan", Guid.Parse("00000000-0000-0000-0000-000000000023"), "MRI Policy", content, "Coverage", 0,
                jurisdiction: "US", planType: "Medicaid", effective: new DateOnly(2026, 1, 1)),
            Chunk("future-effective", Guid.Parse("00000000-0000-0000-0000-000000000024"), "MRI Policy", content, "Coverage", 0,
                jurisdiction: "US", planType: "Commercial", effective: new DateOnly(2026, 2, 1)),
            Chunk("expired", Guid.Parse("00000000-0000-0000-0000-000000000025"), "MRI Policy", content, "Coverage", 0,
                jurisdiction: "US", planType: "Commercial", effective: new DateOnly(2025, 1, 1), expiration: new DateOnly(2026, 1, 14)),
        };
        var results = await SearchAsync(question, chunks, "US", "Commercial");

        Assert.Equal(["eligible"], results.Select(result => result.Chunk.Id));
    }

    [Fact]
    public async Task DeterministicRankingIsStableAcrossCorpusInputOrder()
    {
        const string question = "What current MRI authorization requires documented conservative treatment?";
        const string content = "Current MRI authorization requires documented conservative treatment.";
        var first = Chunk("first", Guid.Parse("00000000-0000-0000-0000-000000000031"), "MRI Policy", content, "Coverage", 0);
        var second = Chunk("second", Guid.Parse("00000000-0000-0000-0000-000000000031"), "MRI Policy", content, "Coverage", 1);
        var forward = await SearchAsync(question, [first, second], "US", "Commercial");
        var reverse = await SearchAsync(question, [second, first], "US", "Commercial");

        Assert.Equal(["first", "second"], forward.Select(result => result.Chunk.Id));
        Assert.Equal(forward.Select(result => result.Chunk.Id), reverse.Select(result => result.Chunk.Id));
        Assert.Equal(forward.Select(result => result.Score), reverse.Select(result => result.Score));
        Assert.Equal(forward.Select(result => result.MatchedTerms), reverse.Select(result => result.MatchedTerms));
    }

    private static async Task<JsonDocument> RunAllAsync(HttpClient client)
    {
        using var response = await client.PostAsync("/api/evaluations/run", content: null);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    private static JsonElement Find(JsonElement root, string id) =>
        root.GetProperty("results").EnumerateArray().Single(result => result.GetProperty("id").GetString() == id);

    private static string Describe(JsonElement result) =>
        JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });

    private static async Task<(IReadOnlyList<PolicySearchResult> Results, GroundedModelResponse Response)>
        SearchAndAnswerAsync(string question, IReadOnlyList<PolicyChunk> chunks)
    {
        var results = await SearchAsync(question, chunks, "US", "Commercial");
        var model = new DeterministicGroundedLanguageModelService(
            Options.Create(new LocalRagOptions { MinimumRelevanceScore = 2.0 }));
        var response = await model.GenerateGroundedResponseAsync(question, results, CancellationToken.None);
        return (results, response);
    }

    private static async Task<IReadOnlyList<PolicySearchResult>> SearchAsync(
        string question, IReadOnlyList<PolicyChunk> chunks, string? jurisdiction, string? planType)
    {
        var repository = new InMemoryPolicyChunkRepository();
        await repository.AddRangeAsync(chunks, CancellationToken.None);
        var search = new InMemoryPolicySearchService(repository, new FixedClock(EvaluationClock));
        return await search.SearchAsync(
            new PolicySearchRequest(question, jurisdiction, planType, 10), CancellationToken.None);
    }

    private static PolicyChunk Chunk(
        string id,
        Guid documentId,
        string title,
        string content,
        string section,
        int chunkIndex,
        string jurisdiction = "US",
        string planType = "Commercial",
        DateOnly? effective = null,
        DateOnly? expiration = null) => new(
            id, documentId, title, content, section, 1, chunkIndex, effective, expiration, jurisdiction, planType);

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }

    private sealed class EvaluationApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder
            .UseEnvironment("Development");
    }
}
