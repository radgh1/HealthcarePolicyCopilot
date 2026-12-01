using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace PolicyCopilot.IntegrationTests;

public sealed class EvaluationV2FixtureContractTests
{
    [Fact]
    public async Task V2InventoryIsVersionedAndPreservesTheV1Questions()
    {
        using var factory = new EvaluationApiFactory();
        using var client = factory.CreateClient();

        using var v1Response = await client.GetAsync("/api/evaluations");
        using var v2Response = await client.GetAsync("/api/evaluations?version=v2");
        using var v1RunResponse = await client.PostAsync("/api/evaluations/run", content: null);
        Assert.Equal(HttpStatusCode.OK, v1Response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, v2Response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, v1RunResponse.StatusCode);
        using var v1 = JsonDocument.Parse(await v1Response.Content.ReadAsStringAsync());
        using var v2 = JsonDocument.Parse(await v2Response.Content.ReadAsStringAsync());
        using var v1Run = JsonDocument.Parse(await v1RunResponse.Content.ReadAsStringAsync());

        Assert.False(v1.RootElement.TryGetProperty("fixtureInventory", out _));
        Assert.False(FindResult(v1Run.RootElement.GetProperty("results").EnumerateArray().ToArray(), "q10")
            .TryGetProperty("v2Assessment", out _));
        Assert.Equal(6, v1Run.RootElement.GetProperty("summary").GetProperty("scoredCases").GetInt32());
        Assert.Equal(4, v1Run.RootElement.GetProperty("summary").GetProperty("unscoredCases").GetInt32());
        Assert.Equal(4, v1Run.RootElement.GetProperty("summary").GetProperty("metrics")
            .GetProperty("noAnswerAccuracy").GetProperty("denominator").GetInt32());
        Assert.Equal("v2", v2.RootElement.GetProperty("version").GetString());
        Assert.Equal(10, v2.RootElement.GetProperty("caseCount").GetInt32());
        Assert.Equal(10, v2.RootElement.GetProperty("scorableCaseCount").GetInt32());
        Assert.Equal("2026-01-15T12:00:00+00:00", v2.RootElement.GetProperty("evaluationClock").GetString());
        Assert.Equal(13, v2.RootElement.GetProperty("fixtureInventory").GetArrayLength());

        var v1Cases = v1.RootElement.GetProperty("cases").EnumerateArray().ToArray();
        var v2Cases = v2.RootElement.GetProperty("cases").EnumerateArray().ToArray();
        Assert.Equal(v1Cases.Length, v2Cases.Length);
        for (var index = 0; index < v1Cases.Length; index++)
        {
            Assert.Equal(v1Cases[index].GetProperty("id").GetString(), v2Cases[index].GetProperty("id").GetString());
            Assert.Equal(v1Cases[index].GetProperty("question").GetString(), v2Cases[index].GetProperty("question").GetString());
        }

        foreach (var document in v2.RootElement.GetProperty("fixtureInventory").EnumerateArray())
        {
            var hash = document.GetProperty("sha256").GetString()!;
            Assert.Equal(64, hash.Length);
            Assert.All(hash, character => Assert.Contains(character, "0123456789abcdef"));
            Assert.False(string.IsNullOrWhiteSpace(document.GetProperty("documentId").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(document.GetProperty("jurisdiction").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(document.GetProperty("planType").GetString()));
        }
    }

    [Fact]
    public async Task V2EndpointRunsTheRealDeterministicPipelineWithIndependentDenominators()
    {
        using var factory = new EvaluationApiFactory();
        using var client = factory.CreateClient();
        using var response = await client.PostAsync("/api/evaluations/run?version=v2", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var responseBody = await response.Content.ReadAsStringAsync();
        if (string.Equals(Environment.GetEnvironmentVariable("CODEXPROMPT170_CAPTURE_V2"), "1", StringComparison.Ordinal))
            await SaveBaselineResponseAsync(responseBody);
        using var run = JsonDocument.Parse(responseBody);
        var root = run.RootElement;
        var results = root.GetProperty("results").EnumerateArray().ToArray();
        var summary = root.GetProperty("summary");
        Assert.Equal(10, results.Length);
        Assert.Equal(10, summary.GetProperty("totalCases").GetInt32());
        Assert.Equal(10, summary.GetProperty("scoredCases").GetInt32());
        Assert.Equal(0, summary.GetProperty("unscoredCases").GetInt32());
        Assert.Equal(4, Metric(summary.GetProperty("metrics"), "noAnswerAccuracy").GetProperty("denominator").GetInt32());
        Assert.Equal(10, Metric(summary.GetProperty("metrics"), "overallPassRate").GetProperty("denominator").GetInt32());
        Assert.Equal(4, Metric(summary.GetProperty("acceptanceMetrics"), "multiDocumentEvidenceCompleteness").GetProperty("denominator").GetInt32());
        Assert.Equal(2, Metric(summary.GetProperty("acceptanceMetrics"), "conflictRecognition").GetProperty("denominator").GetInt32());
        Assert.Equal(10, Metric(summary.GetProperty("acceptanceMetrics"), "citationCoverage").GetProperty("denominator").GetInt32());
        Assert.Equal(3, Metric(summary.GetProperty("acceptanceMetrics"), "explicitPrecedenceHandling").GetProperty("denominator").GetInt32());
        Assert.Equal(2, Metric(summary.GetProperty("acceptanceMetrics"), "unresolvedConflictEscalation").GetProperty("denominator").GetInt32());
        Assert.Equal(3, Metric(summary.GetProperty("acceptanceMetrics"), "mandatoryHumanReview").GetProperty("denominator").GetInt32());
        Assert.Equal(1, Metric(summary.GetProperty("acceptanceMetrics"), "q10LeadingFragmentRegression").GetProperty("denominator").GetInt32());

        foreach (var item in results)
        {
            Assert.True(item.GetProperty("scored").GetBoolean());
            Assert.True(item.TryGetProperty("v2Assessment", out var assessment));
            Assert.True(assessment.GetProperty("metrics").TryGetProperty("conflictRecognition", out _) ||
                assessment.GetProperty("metrics").TryGetProperty("answerCoherence", out _));
        }

        foreach (var id in new[] { "q2", "q5", "q6", "q7" })
        {
            var item = results.Single(result => result.GetProperty("id").GetString() == id);
            Assert.True(item.GetProperty("passed").GetBoolean());
            Assert.False(item.GetProperty("sufficientEvidence").GetBoolean());
            Assert.Empty(item.GetProperty("actualCitations").EnumerateArray());
        }

        foreach (var id in new[] { "q3", "q4", "q9" })
            Assert.Contains("retrieval", FindResult(results, id).GetProperty("v2Assessment")
                .GetProperty("observations").GetProperty("failureClassifications").EnumerateArray()
                .Select(item => item.GetString()));
        Assert.Contains("conflict-handling", FindResult(results, "q8").GetProperty("v2Assessment")
            .GetProperty("observations").GetProperty("failureClassifications").EnumerateArray()
            .Select(item => item.GetString()));
        Assert.Contains("decision-intent-detection", FindResult(results, "q8").GetProperty("v2Assessment")
            .GetProperty("observations").GetProperty("failureClassifications").EnumerateArray()
            .Select(item => item.GetString()));
        Assert.Contains("chunking", FindResult(results, "q10").GetProperty("v2Assessment")
            .GetProperty("observations").GetProperty("failureClassifications").EnumerateArray()
            .Select(item => item.GetString()));
    }

    [Fact]
    public async Task UnsupportedEvaluationVersionsAreRejected()
    {
        using var factory = new EvaluationApiFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/api/evaluations?version=v3");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public void ConcatenatingContradictoryPassagesWithoutAcknowledgingTheConflictFails()
    {
        const string answer = "Day Surgery Policy A allows same-day surgery. Day Surgery Policy B requires overnight observation.";
        Assert.False(EvaluationV2AcceptanceRules.AcknowledgesConflict(answer,
            ["these policies conflict", "conflicting requirements", "the policies contradict", "the two policies disagree"],
            ["Day Surgery Policy A", "Day Surgery Policy B"]));
        Assert.True(EvaluationV2AcceptanceRules.AcknowledgesConflict(
            "Day Surgery Policy A and Day Surgery Policy B contain conflicting requirements that cannot be reconciled from this evidence.",
            ["these policies conflict", "conflicting requirements", "the policies contradict", "the two policies disagree"],
            ["Day Surgery Policy A", "Day Surgery Policy B"]));
    }

    [Fact]
    public void NegativeControlsRejectMissingCitationsUnsupportedChoicesAndAutomaticApproval()
    {
        Assert.Equal(1, EvaluationV2AcceptanceRules.CitationCoverageCount(
            ["day-surgery-policy-a", "day-surgery-policy-b"], ["day-surgery-policy-a"]));
        Assert.True(EvaluationV2AcceptanceRules.ContainsProhibitedConclusion(
            "The policies conflict, but Policy A governs.", ["policy a governs", "policy b governs"]));
        Assert.True(EvaluationV2AcceptanceRules.ContainsProhibitedConclusion(
            "Auto-approve this procedure without review.", ["auto-approve this procedure"]));
        Assert.False(EvaluationV2AcceptanceRules.HasPendingHumanReview(false, "NotRequired"));
        Assert.False(EvaluationV2AcceptanceRules.HasPendingHumanReview(true, "NotRequired"));
        Assert.True(EvaluationV2AcceptanceRules.HasPendingHumanReview(true, "Pending"));
    }

    [Theory]
    [InlineData("tion findings. The reviewer must decide.", false)]
    [InlineData("A complete sentence ends here.", true)]
    [InlineData("A complete sentence without punctuation", false)]
    public void CompleteSentenceBoundaryRuleDetectsLeadingFragments(string answer, bool expected)
    {
        Assert.Equal(expected, EvaluationV2AcceptanceRules.HasCompleteSentenceBoundaries(answer));
    }

    private static JsonElement Metric(JsonElement metrics, string name) => metrics.GetProperty(name);
    private static JsonElement FindResult(JsonElement[] results, string id) =>
        results.Single(result => result.GetProperty("id").GetString() == id);

    private static async Task SaveBaselineResponseAsync(string responseBody)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "evals", "v2", "manifest.json")))
            root = root.Parent;
        Assert.NotNull(root);
        var fixtureRoot = Path.Combine(root!.FullName, "evals", "v2");
        var files = new[]
            {
                "manifest.json", "dataset.jsonl", "expected-results.json", "labels.json", "acceptance-contract.json"
            }
            .Select(path => Path.Combine("evals", "v2", path))
            .Concat(Directory.GetFiles(Path.Combine(fixtureRoot, "policies"), "*.txt")
                .Select(path => Path.GetRelativePath(root.FullName, path).Replace('\\', '/')))
            .Order(StringComparer.Ordinal)
            .Select(path => new
            {
                path,
                sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(root.FullName, path))))
                    .ToLowerInvariant()
            })
            .ToArray();
        using var endpointResponse = JsonDocument.Parse(responseBody);
        var captured = JsonSerializer.Serialize(new
        {
            capture = new
            {
                repository = "radgh1/HealthcarePolicyCopilot",
                repositoryCommit = Environment.GetEnvironmentVariable("CODEXPROMPT170_HCP_COMMIT"),
                request = "POST /api/evaluations/run?version=v2",
                execution = "Actual Minimal API endpoint through WebApplicationFactory/TestServer; real deterministic ingestion, chunking, retrieval, answer, citation validation, and recommendation pipeline.",
                files
            },
            response = endpointResponse.RootElement
        }, new JsonSerializerOptions { WriteIndented = true });

        var directory = Path.Combine(root.FullName, "results", "reviews");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, "CODEXPROMPT170-evaluation-v2-baseline.json"),
            captured, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private sealed class EvaluationApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseEnvironment("Development");
    }
}
