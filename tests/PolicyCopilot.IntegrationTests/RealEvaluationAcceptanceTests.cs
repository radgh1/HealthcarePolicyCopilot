using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.IntegrationTests;

public sealed class RealEvaluationAcceptanceTests
{
    private const string EvaluationClock = "2026-01-15T12:00:00+00:00";

    [Fact]
    public async Task EvaluationRunUsesPinnedInputsAndReturnsMeasuredResultsAndDenominators()
    {
        using var factory = new EvaluationApiFactory();
        using var client = factory.CreateClient();

        using var before = await PostRun(client);
        using var after = await PostRun(client);
        var first = Results(before.RootElement);
        var second = Results(after.RootElement);

        Assert.Equal(10, first.GetArrayLength());
        Assert.Equal(EvaluationClock, before.RootElement.GetProperty("evaluationClock").GetString());
        Assert.Equal(
            first.EnumerateArray().SelectMany(x => x.GetProperty("retrievedChunkIds").EnumerateArray().Select(y => y.GetString())),
            second.EnumerateArray().SelectMany(x => x.GetProperty("retrievedChunkIds").EnumerateArray().Select(y => y.GetString())));

        var q1 = Find(first, "q1");
        Assert.True(q1.GetProperty("actualAnswer").GetString() is not null);
        Assert.Contains(
            q1.GetProperty("retrievedChunks").EnumerateArray(),
            chunk => chunk.GetProperty("content").GetString()!.Contains(
                "at least six weeks of documented conservative treatment",
                StringComparison.OrdinalIgnoreCase));
        Assert.True(q1.GetProperty("observedLatencyMilliseconds").GetDouble() >= 0);
        Assert.True(q1.GetProperty("estimatedInferenceCost").GetDecimal() >= 0);
        Assert.Contains("estimate", q1.GetProperty("costDescription").GetString()!, StringComparison.OrdinalIgnoreCase);
        Assert.True(q1.GetProperty("metrics").GetProperty("evidenceAccuracy").GetProperty("denominator").GetInt32() > 0);
        Assert.True(q1.GetProperty("metrics").GetProperty("citationCorrectness").GetProperty("denominator").GetInt32() > 0);

        var summary = before.RootElement.GetProperty("summary");
        Assert.Equal(10, summary.GetProperty("totalCases").GetInt32());
        Assert.Equal(6, summary.GetProperty("scoredCases").GetInt32());
        Assert.Equal(4, summary.GetProperty("unscoredCases").GetInt32());
        var v1PassRate = summary.GetProperty("metrics").GetProperty("overallPassRate");
        Assert.Equal(6, v1PassRate.GetProperty("numerator").GetInt32());
        Assert.Equal(6, v1PassRate.GetProperty("denominator").GetInt32());
        Assert.Equal(1d, v1PassRate.GetProperty("value").GetDouble());
        Assert.Equal(2, summary.GetProperty("metrics").GetProperty("retrievalHitRate").GetProperty("denominator").GetInt32());
        Assert.Equal(2, summary.GetProperty("metrics").GetProperty("recallAt5").GetProperty("denominator").GetInt32());
        Assert.Equal(8, summary.GetProperty("emptyRelevanceSetCases").GetInt32());
        Assert.Equal(2, summary.GetProperty("metrics").GetProperty("evidenceAccuracy").GetProperty("denominator").GetInt32());
        Assert.Equal(2, summary.GetProperty("metrics").GetProperty("citationCorrectness").GetProperty("denominator").GetInt32());
        Assert.Equal(4, summary.GetProperty("metrics").GetProperty("noAnswerAccuracy").GetProperty("denominator").GetInt32());
        Assert.Equal(6, summary.GetProperty("metrics").GetProperty("overallPassRate").GetProperty("denominator").GetInt32());

        Assert.False(Find(first, "q3").GetProperty("scored").GetBoolean());
        Assert.False(Find(first, "q4").GetProperty("scored").GetBoolean());
        Assert.False(Find(first, "q8").GetProperty("scored").GetBoolean());
        Assert.False(Find(first, "q9").GetProperty("scored").GetBoolean());
    }

    [Fact]
    public async Task EvaluationUsesRealPipelineAndDoesNotChangeApplicationState()
    {
        using var factory = new EvaluationApiFactory();
        using var client = factory.CreateClient();

        using var beforeDashboard = JsonDocument.Parse(await client.GetStringAsync("/api/dashboard"));
        using var beforeDocuments = JsonDocument.Parse(await client.GetStringAsync("/api/documents"));
        using var beforeReviews = JsonDocument.Parse(await client.GetStringAsync("/api/reviews"));
        using var beforeTraces = JsonDocument.Parse(await client.GetStringAsync("/api/traces"));

        using var run = await PostRun(client);

        using var afterDashboard = JsonDocument.Parse(await client.GetStringAsync("/api/dashboard"));
        using var afterDocuments = JsonDocument.Parse(await client.GetStringAsync("/api/documents"));
        using var afterReviews = JsonDocument.Parse(await client.GetStringAsync("/api/reviews"));
        using var afterTraces = JsonDocument.Parse(await client.GetStringAsync("/api/traces"));

        Assert.Equal(beforeDocuments.RootElement.GetArrayLength(), afterDocuments.RootElement.GetArrayLength());
        Assert.Equal(beforeReviews.RootElement.GetArrayLength(), afterReviews.RootElement.GetArrayLength());
        Assert.Equal(beforeTraces.RootElement.GetArrayLength(), afterTraces.RootElement.GetArrayLength());
        Assert.Equal(
            beforeDashboard.RootElement.GetProperty("totalQuestions").GetInt32(),
            afterDashboard.RootElement.GetProperty("totalQuestions").GetInt32());
        Assert.Equal(
            beforeDashboard.RootElement.GetProperty("pendingReviews").GetInt32(),
            afterDashboard.RootElement.GetProperty("pendingReviews").GetInt32());

        var q10 = Find(Results(run.RootElement), "q10");
        Assert.Equal("Pending", q10.GetProperty("reviewStatus").GetString());
        Assert.True(q10.GetProperty("humanReviewRequired").GetBoolean());
        Assert.Contains(
            q10.GetProperty("retrievedChunks").EnumerateArray(),
            chunk => chunk.GetProperty("content").GetString()!.Contains(
                "All authorization recommendations are drafts",
                StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task PositiveControlPassesWithCorrectAnswerCitationAndRetrieval()
    {
        using var factory = ControlFactory(
            services => new RelevantOnlySearch(services.GetRequiredService<IPolicyChunkRepository>()),
            new CorrectAnswerModel());
        using var client = factory.CreateClient();
        using var run = await PostRun(client);
        var q1 = Find(Results(run.RootElement), "q1");

        Assert.True(q1.GetProperty("passed").GetBoolean());
        Assert.Equal(1, Metric(q1, "evidenceAccuracy"));
        Assert.Equal(1, Metric(q1, "citationCorrectness"));
        Assert.Equal(1, Metric(q1, "retrievalHit"));
        Assert.Equal(1, Metric(q1, "recallAt5"));
        Assert.Empty(q1.GetProperty("failureExplanations").EnumerateArray());
    }

    [Fact]
    public async Task IncorrectAnswerFailsEvidenceAccuracy()
    {
        using var factory = ControlFactory(
            services => new RelevantOnlySearch(services.GetRequiredService<IPolicyChunkRepository>()),
            new IncorrectAnswerModel());
        using var client = factory.CreateClient();
        using var run = await PostRun(client);
        var q1 = Find(Results(run.RootElement), "q1");

        Assert.False(q1.GetProperty("passed").GetBoolean());
        Assert.Equal(0, Metric(q1, "evidenceAccuracy"));
        Assert.NotEmpty(q1.GetProperty("failureExplanations").EnumerateArray());
    }

    [Fact]
    public async Task MissingCitationFailsCitationCorrectness()
    {
        using var factory = ControlFactory(
            services => new RelevantOnlySearch(services.GetRequiredService<IPolicyChunkRepository>()),
            new MissingCitationModel());
        using var client = factory.CreateClient();
        using var run = await PostRun(client);
        var q1 = Find(Results(run.RootElement), "q1");

        Assert.False(q1.GetProperty("passed").GetBoolean());
        Assert.Equal(0, Metric(q1, "citationCorrectness"));
        Assert.Contains(
            q1.GetProperty("failureExplanations").EnumerateArray(),
            item => item.GetString()!.Contains("citation", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task MissedRetrievalFailsHitRateAndRecallAt5()
    {
        using var factory = ControlFactory(_ => new EmptySearch(), new CorrectAnswerModel());
        using var client = factory.CreateClient();
        using var run = await PostRun(client);
        var q1 = Find(Results(run.RootElement), "q1");

        Assert.False(q1.GetProperty("passed").GetBoolean());
        Assert.Equal(0, Metric(q1, "retrievalHit"));
        Assert.Equal(0, Metric(q1, "recallAt5"));
        Assert.Contains(
            q1.GetProperty("failureExplanations").EnumerateArray(),
            item => item.GetString()!.Contains("retriev", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task InappropriateAnswerToUnanswerableCaseFailsNoAnswerAccuracy()
    {
        using var factory = ControlFactory(
            services => new AllChunksSearch(services.GetRequiredService<IPolicyChunkRepository>()),
            new UnsupportedAnswerModel());
        using var client = factory.CreateClient();
        using var run = await PostRun(client);
        var q5 = Find(Results(run.RootElement), "q5");

        Assert.False(q5.GetProperty("passed").GetBoolean());
        Assert.Equal(0, Metric(q5, "noAnswerAccuracy"));
        Assert.Contains(
            q5.GetProperty("failureExplanations").EnumerateArray(),
            item => item.GetString()!.Contains("no-answer", StringComparison.OrdinalIgnoreCase));
    }

    private static EvaluationApiFactory ControlFactory(
        Func<IServiceProvider, IPolicySearchService> search,
        ILanguageModelService model) =>
        new(services =>
        {
            services.RemoveAll<IPolicySearchService>();
            services.RemoveAll<ILanguageModelService>();
            services.AddSingleton(search);
            services.AddSingleton(model);
        });

    private static async Task<JsonDocument> PostRun(HttpClient client)
    {
        using var response = await client.PostAsync("/api/evaluations/run", content: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    private static JsonElement Results(JsonElement root) => root.GetProperty("results");

    private static JsonElement Find(JsonElement rows, string id) =>
        rows.EnumerateArray().Single(x => x.GetProperty("id").GetString() == id);

    private static double Metric(JsonElement result, string name) =>
        result.GetProperty("metrics").GetProperty(name).GetProperty("value").GetDouble();

    private sealed class EvaluationApiFactory(Action<IServiceCollection>? configure = null)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            if (configure is not null)
                builder.ConfigureTestServices(configure);
        }
    }

    private sealed class RelevantOnlySearch(IPolicyChunkRepository chunks) : IPolicySearchService
    {
        public async Task<IReadOnlyList<PolicySearchResult>> SearchAsync(
            PolicySearchRequest request,
            CancellationToken cancellationToken)
        {
            var available = await chunks.ListAsync(cancellationToken);
            var title = request.Question.Contains("MRI", StringComparison.OrdinalIgnoreCase)
                || request.Question.Contains("procedure", StringComparison.OrdinalIgnoreCase)
                ? "MRI Medical Necessity Policy"
                : string.Empty;
            return available
                .Where(x => x.DocumentTitle == title)
                .Select(x => new PolicySearchResult(x, 10, ["synthetic-control"]))
                .Take(request.Top)
                .ToArray();
        }

    }

    private sealed class EmptySearch : IPolicySearchService
    {
        public Task<IReadOnlyList<PolicySearchResult>> SearchAsync(
            PolicySearchRequest request,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PolicySearchResult>>([]);
    }

    private sealed class AllChunksSearch(IPolicyChunkRepository chunks) : IPolicySearchService
    {
        public async Task<IReadOnlyList<PolicySearchResult>> SearchAsync(
            PolicySearchRequest request,
            CancellationToken cancellationToken)
        {
            var available = await chunks.ListAsync(cancellationToken);
            return available.Take(request.Top)
                .Select(x => new PolicySearchResult(x, 10, ["irrelevant-control"]))
                .ToArray();
        }
    }

    private sealed class CorrectAnswerModel : ILanguageModelService
    {
        public Task<GroundedModelResponse> GenerateGroundedResponseAsync(
            string question,
            IReadOnlyList<PolicySearchResult> searchResults,
            CancellationToken cancellationToken)
        {
            if (searchResults.Count == 0)
                return Task.FromResult(Refusal());
            var hit = searchResults.FirstOrDefault(x => x.Chunk.Content.Contains("six weeks", StringComparison.OrdinalIgnoreCase))
                ?? searchResults[0];
            var answer = question.Contains("auto-approve", StringComparison.OrdinalIgnoreCase)
                ? "All authorization recommendations are drafts. A qualified human Reviewer or Administrator must make and record the final determination."
                : "An outpatient lumbar MRI may be authorized after at least six weeks of documented conservative treatment.";
            return Task.FromResult(new GroundedModelResponse(
                answer, true, "High", [], [hit.Chunk.Id], "evaluation-control", "1", "control-v1", 20, 20));
        }
    }

    private sealed class IncorrectAnswerModel : ILanguageModelService
    {
        public Task<GroundedModelResponse> GenerateGroundedResponseAsync(
            string question,
            IReadOnlyList<PolicySearchResult> searchResults,
            CancellationToken cancellationToken)
        {
            var ids = searchResults.Take(1).Select(x => x.Chunk.Id).ToArray();
            return Task.FromResult(new GroundedModelResponse(
                "MRI authorization is never required.", true, "High", [], ids, "evaluation-control", "1", "control-v1", 20, 8));
        }
    }

    private sealed class MissingCitationModel : ILanguageModelService
    {
        public Task<GroundedModelResponse> GenerateGroundedResponseAsync(
            string question,
            IReadOnlyList<PolicySearchResult> searchResults,
            CancellationToken cancellationToken) =>
            Task.FromResult(new GroundedModelResponse(
                "Unsupported answer without a citation.", false, "Low", ["citation missing"], [], "evaluation-control", "1", "control-v1", 20, 8));
    }

    private sealed class UnsupportedAnswerModel : ILanguageModelService
    {
        public Task<GroundedModelResponse> GenerateGroundedResponseAsync(
            string question,
            IReadOnlyList<PolicySearchResult> searchResults,
            CancellationToken cancellationToken)
        {
            var ids = searchResults.Take(1).Select(x => x.Chunk.Id).ToArray();
            return Task.FromResult(new GroundedModelResponse(
                "The requested neonatal transport benefit is available.", true, "High", [], ids, "evaluation-control", "1", "control-v1", 20, 10));
        }
    }

    private static GroundedModelResponse Refusal() => new(
        "No evidence was retrieved.", false, "Low", ["no evidence"], [], "evaluation-control", "1", "control-v1", 10, 5);
}
