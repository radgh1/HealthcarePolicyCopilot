using System.Net;
using System.Text;
using Bunit;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using PolicyCopilot.Web.Components.Pages;
using PolicyCopilot.Web.Services;
using Xunit;

namespace PolicyCopilot.WebTests;

public sealed class EvaluationPageTests : TestContext
{
    [Fact]
    public void DisplaysBackendPartialSuccessMetricsAndActualCaseEvidence()
    {
        Services.AddSingleton<IPolicyCopilotApiClient>(new EvaluationStubApi
        {
            RunAllResponse = PartialRun()
        });

        var cut = RenderComponent<Evaluations>();
        cut.WaitForAssertion(() => cut.Find("[data-testid='run-all']").Click());
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("1/2 (50.0%)"));

        cut.Find("[data-testid='outcome-q1']").TextContent.Should().Be("Passed");
        cut.Find("[data-testid='outcome-q7']").TextContent.Should().Be("Failed");
        cut.Find("[data-testid='outcome-q3']").TextContent.Should().Contain("Unscored");
        cut.Markup.Should().ContainAll("Passed cases", "Failed cases", "Unscored cases", "Not run",
            "2/2 (100.0%)", "3/4 (75.0%)", "Observed latency", "estimated",
            "MRI authorization may be considered", "MRI Medical Necessity Policy",
            "Recommendations remain drafts until a human reviewer decides.");
        cut.Markup.Should().Contain("Actual answer:").And.Contain("Failure explanations");
    }

    [Fact]
    public void SuccessfulApiRunDoesNotManufacturePassingResults()
    {
        Services.AddSingleton<IPolicyCopilotApiClient>(new EvaluationStubApi
        {
            RunAllResponse = PartialRun()
        });

        var cut = RenderComponent<Evaluations>();
        cut.WaitForAssertion(() => cut.Find("[data-testid='run-all']").Click());
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("Evaluation API execution completed."));

        cut.FindAll("[aria-label='Evaluation case counts'] .metric-card")
            .Single(card => card.TextContent.Contains("Passed cases", StringComparison.Ordinal))
            .TextContent.Should().Contain("1");
        cut.FindAll("[aria-label='Evaluation case counts'] .metric-card")
            .Single(card => card.TextContent.Contains("Failed cases", StringComparison.Ordinal))
            .TextContent.Should().Contain("1");
        cut.Markup.Should().NotContain("All deterministic evaluations passed");
        cut.Find("[data-testid='outcome-q7']").TextContent.Should().Be("Failed");
    }

    [Fact]
    public void FailedAndUnscoredCasesHaveDifferentOutcomesAndExplanations()
    {
        Services.AddSingleton<IPolicyCopilotApiClient>(new EvaluationStubApi
        {
            RunAllResponse = PartialRun()
        });

        var cut = RenderComponent<Evaluations>();
        cut.WaitForAssertion(() => cut.Find("[data-testid='run-all']").Click());
        cut.WaitForAssertion(() => cut.Find("[data-testid='outcome-q7']").TextContent.Should().Be("Failed"));

        cut.Find("[data-testid='outcome-q3']").TextContent.Should().Be("Unscored");
        cut.Find("[data-testid='evaluation-case-q7']").TextContent.Should().Contain("The answer omitted a required fact.");
        cut.Find("[data-testid='evaluation-case-q3']").TextContent.Should().Contain("No matching policy pair is present in the fixture.");
    }

    [Fact]
    public void UndefinedMetricsAreShownAsNotMeasuredInsteadOfZeroPercent()
    {
        var api = new EvaluationStubApi { SingleResponse = ResultCase("q3", false, null, "Not scored.") };
        Services.AddSingleton<IPolicyCopilotApiClient>(api);

        var cut = RenderComponent<Evaluations>();
        cut.WaitForAssertion(() => cut.Find("[data-testid='run-case-q3']").Click());
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("Not measured (0/0)"));

        cut.Markup.Should().NotContain("0/0 (0.0%)");
        cut.Markup.Should().NotContain("100.0%");
    }

    [Fact]
    public void IndividualRunDisplaysTheReturnedCaseOutcome()
    {
        var api = new EvaluationStubApi { SingleResponse = ResultCase("q7", true, false, failures: ["The answer omitted a required fact."]) };
        Services.AddSingleton<IPolicyCopilotApiClient>(api);

        var cut = RenderComponent<Evaluations>();
        cut.WaitForAssertion(() => cut.Find("[data-testid='run-case-q7']").Click());
        cut.WaitForAssertion(() => cut.Find("[data-testid='outcome-q7']").TextContent.Should().Be("Failed"));

        api.LastRunCaseId.Should().Be("q7");
        cut.Markup.Should().Contain("Measured case outcome: Failed");
        cut.Find("[data-testid='evaluation-case-q7']").TextContent.Should().Contain("The answer omitted a required fact.");
        cut.Find("[data-testid='outcome-q1']").TextContent.Should().Be("Not run");
    }

    [Fact]
    public void CatalogStartsAsNotRunAndLoadingAndErrorStatesRemainVisible()
    {
        var pendingCatalog = new TaskCompletionSource<ApiResult<EvaluationEnvelope>>(TaskCreationOptions.RunContinuationsAsynchronously);
        Services.AddSingleton<IPolicyCopilotApiClient>(new EvaluationStubApi { CatalogResponse = pendingCatalog.Task });

        var cut = RenderComponent<Evaluations>();
        cut.Markup.Should().Contain("Loading…");
        pendingCatalog.SetResult(ApiResult<EvaluationEnvelope>.Failure("Evaluation catalog unavailable"));
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("Unable to load.").And.Contain("Evaluation catalog unavailable"));

        var counts = cut.FindAll("[aria-label='Evaluation case counts'] .metric-card");
        counts.Should().BeEmpty();
    }

    private static EvaluationEnvelope Catalog() => new(
    [
        CatalogCase("q1", true),
        CatalogCase("q7", true),
        CatalogCase("q3", false, "No matching policy pair is present in the fixture."),
        CatalogCase("q4", false, "Required rehabilitation criteria are absent from the fixture.")
    ],
    new EvaluationSummary(4, 0, null, null, null, null, null, null, 0, 2, 0,
        "Estimated inference cost from local configured rates.", EmptyMetricSet()),
    "2026-01-15T12:00:00+00:00");

    private static EvaluationExecutionEnvelope PartialRun()
    {
        var results = new[]
        {
            ResultCase("q1", true, true),
            ResultCase("q7", true, false, failures: ["The answer omitted a required fact."]),
            ResultCase("q3", false, null, "No matching policy pair is present in the fixture."),
            ResultCase("q4", false, null, "Required rehabilitation criteria are absent from the fixture.")
        };
        var metrics = new EvaluationMetricSet(Metric(1, 2), Metric(2, 2), Metric(2, 2),
            Metric(3, 4), Metric(0, 1), Metric(1, 2));
        var summary = new EvaluationSummary(4, 1, 0.5, 0.5, 1, 1, 5.5, 0.0001m,
            2, 2, 0, "Estimated inference cost from local configured rates.", metrics);
        return new EvaluationExecutionEnvelope("2026-01-15T12:00:00+00:00", results, summary);
    }

    private static EvaluationCatalogCase CatalogCase(string id, bool scored, string? reason = null) =>
        new(id, $"Question {id}", "synthetic", "US", "Commercial",
            System.Text.Json.JsonSerializer.SerializeToElement(new { id }), scored, reason, [], null);

    private static EvaluationResultCase ResultCase(string id, bool scored, bool? passed, string? reason = null,
        string[]? failures = null)
    {
        var metrics = id switch
        {
            "q1" => new Dictionary<string, EvaluationMetric>
            {
                ["evidenceAccuracy"] = Metric(1, 1), ["citationCorrectness"] = Metric(1, 1),
                ["retrievalHit"] = Metric(1, 1), ["recallAt5"] = Metric(1, 2),
                ["noAnswerAccuracy"] = Metric(0, 0), ["overallPassRate"] = Metric(1, 1)
            },
            "q7" => new Dictionary<string, EvaluationMetric>
            {
                ["evidenceAccuracy"] = Metric(0, 1), ["citationCorrectness"] = Metric(1, 1),
                ["retrievalHit"] = Metric(1, 1), ["recallAt5"] = Metric(2, 2),
                ["noAnswerAccuracy"] = Metric(0, 1), ["overallPassRate"] = Metric(0, 1)
            },
            _ => new Dictionary<string, EvaluationMetric>
            {
                ["evidenceAccuracy"] = Metric(0, 0), ["citationCorrectness"] = Metric(0, 0),
                ["retrievalHit"] = Metric(0, 0), ["recallAt5"] = Metric(0, 0),
                ["noAnswerAccuracy"] = Metric(0, 0), ["overallPassRate"] = Metric(0, 0)
            }
        };
        var citation = id == "q1" ? new EvaluationCitation("MRI Medical Necessity Policy", "Outpatient imaging", 2,
            "chunk-mri-1", 0, "Prior authorization may be required after six weeks of treatment.") : null;
        var retrieved = id is "q1" or "q7"
            ? [new EvaluationRetrievedChunk(1, "chunk-mri-1", "MRI Medical Necessity Policy", "Outpatient imaging",
                "Prior authorization may be required after six weeks of treatment.", 0.91, ["MRI", "authorization"])]
            : Array.Empty<EvaluationRetrievedChunk>();
        return new EvaluationResultCase(id, $"Question {id}", scored, reason, passed,
            id == "q1" ? "MRI authorization may be considered after documented treatment." : "The answer omitted a required fact.",
            id is "q1" or "q7" ? ["MRI Medical Necessity Policy"] : [], id is "q1" or "q7",
            retrieved.Select(item => item.ChunkId).ToArray(), retrieved, id == "q1" ? "Pending" : "NotRequired",
            id == "q1", 5.5, 0.0000741m, "Estimated inference cost from local configured rates.", metrics,
            failures ?? [], id == "q1" ? ["MRI Medical Necessity Policy"] : [], citation is null ? [] : [citation],
            retrieved.Select(item => item.ChunkId).ToArray(), id is "q1" or "q7", "Accepted", null);
    }

    private static EvaluationMetric Metric(int numerator, int denominator) =>
        new(numerator, denominator, denominator == 0 ? null : (double)numerator / denominator);

    private static EvaluationMetricSet EmptyMetricSet() => new(Metric(0, 0), Metric(0, 0), Metric(0, 0),
        Metric(0, 0), Metric(0, 0), Metric(0, 0));

    private sealed class EvaluationStubApi : IPolicyCopilotApiClient
    {
        public Task<ApiResult<EvaluationEnvelope>> CatalogResponse { get; init; } =
            Task.FromResult(ApiResult<EvaluationEnvelope>.Success(Catalog()));
        public EvaluationExecutionEnvelope? RunAllResponse { get; init; }
        public EvaluationResultCase? SingleResponse { get; init; }
        public string? LastRunCaseId { get; private set; }

        public Task<ApiResult<EvaluationEnvelope>> EvaluationsAsync(CancellationToken ct = default) => CatalogResponse;
        public Task<ApiResult<EvaluationExecutionEnvelope>> RunEvaluationsAsync(CancellationToken ct = default) =>
            Task.FromResult(RunAllResponse is null
                ? ApiResult<EvaluationExecutionEnvelope>.Failure("Run unavailable")
                : ApiResult<EvaluationExecutionEnvelope>.Success(RunAllResponse));
        public Task<ApiResult<EvaluationResultCase>> RunEvaluationAsync(string id, CancellationToken ct = default)
        {
            LastRunCaseId = id;
            return Task.FromResult(SingleResponse is null
                ? ApiResult<EvaluationResultCase>.Failure("Case unavailable")
                : ApiResult<EvaluationResultCase>.Success(SingleResponse));
        }

        private static Task<ApiResult<T>> Failure<T>() => Task.FromResult(ApiResult<T>.Failure("Not used by evaluation tests"));
        public Task<ApiResult<System.Text.Json.JsonElement>> HealthAsync(CancellationToken ct = default) => Failure<System.Text.Json.JsonElement>();
        public Task<ApiResult<DashboardSummary>> DashboardAsync(CancellationToken ct = default) => Failure<DashboardSummary>();
        public Task<ApiResult<DocumentItem[]>> DocumentsAsync(CancellationToken ct = default) => Failure<DocumentItem[]>();
        public Task<ApiResult<System.Text.Json.JsonElement>> DocumentAsync(Guid id, CancellationToken ct = default) => Failure<System.Text.Json.JsonElement>();
        public Task<ApiResult<UploadResult>> UploadAsync(Stream file, string fileName, string title, string jurisdiction, string planType, DateOnly? effective, DateOnly? expiration, string correlationId, CancellationToken ct = default, bool syntheticForDevelopment = false) => Failure<UploadResult>();
        public Task<ApiResult<QuestionResponse>> AskAsync(AskRequest request, CancellationToken ct = default) => Failure<QuestionResponse>();
        public Task<ApiResult<System.Text.Json.JsonElement>> QuestionAsync(Guid id, CancellationToken ct = default) => Failure<System.Text.Json.JsonElement>();
        public Task<ApiResult<ReviewItem[]>> ReviewsAsync(CancellationToken ct = default) => Failure<ReviewItem[]>();
        public Task<ApiResult<ReviewItem>> ReviewAsync(Guid id, CancellationToken ct = default) => Failure<ReviewItem>();
        public Task<ApiResult<ReviewItem>> DecideAsync(Guid id, bool approve, ReviewDecision decision, CancellationToken ct = default) => Failure<ReviewItem>();
        public Task<ApiResult<TraceSummary[]>> TracesAsync(CancellationToken ct = default) => Failure<TraceSummary[]>();
        public Task<ApiResult<System.Text.Json.JsonElement>> TraceAsync(Guid id, CancellationToken ct = default) => Failure<System.Text.Json.JsonElement>();
        public Task<ApiResult<SystemStatus>> SystemStatusAsync(CancellationToken ct = default) => Failure<SystemStatus>();
    }
}

public sealed class EvaluationApiClientContractTests
{
    [Fact]
    public async Task DeserializesCatalogAndRunContractsIncludingNullableMetricValues()
    {
        var handler = new EvaluationResponseHandler();
        var client = new PolicyCopilotApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://localhost") });

        var catalog = await client.EvaluationsAsync();
        catalog.IsSuccess.Should().BeTrue();
        catalog.Value!.Cases.Single().Id.Should().Be("q7");
        catalog.Value.Summary.Metrics!.RecallAt5.Denominator.Should().Be(0);
        catalog.Value.Summary.Metrics.RecallAt5.Value.Should().BeNull();

        var run = await client.RunEvaluationsAsync();
        run.IsSuccess.Should().BeTrue();
        run.Value!.Summary.PassedCases.Should().Be(0);
        run.Value.Results.Single().Passed.Should().BeFalse();
        run.Value.Results.Single().FailureExplanations.Should().Contain("The no-answer result was incorrect.");

        var one = await client.RunEvaluationAsync("q7");
        one.IsSuccess.Should().BeTrue();
        one.Value!.Id.Should().Be("q7");
        handler.LastPath.Should().Be("/api/evaluations/q7/run");
    }

    private sealed class EvaluationResponseHandler : HttpMessageHandler
    {
        public string? LastPath { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastPath = request.RequestUri!.AbsolutePath;
            var body = LastPath switch
            {
                "/api/evaluations" => CatalogJson,
                "/api/evaluations/run" => RunJson,
                _ => CaseJson
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }

        private const string CaseJson = """{"id":"q7","question":"Question q7","scored":true,"reason":null,"passed":false,"actualAnswer":"Wrong answer","actualCitations":[],"sufficientEvidence":true,"retrievedChunkIds":[],"retrievedChunks":[],"reviewStatus":"NotRequired","humanReviewRequired":false,"observedLatencyMilliseconds":1.25,"estimatedInferenceCost":0.0000741,"costDescription":"Estimated local cost.","metrics":{"evidenceAccuracy":{"numerator":0,"denominator":1,"value":0},"citationCorrectness":{"numerator":0,"denominator":1,"value":0},"retrievalHit":{"numerator":0,"denominator":0,"value":null},"recallAt5":{"numerator":0,"denominator":0,"value":null},"noAnswerAccuracy":{"numerator":0,"denominator":1,"value":0},"overallPassRate":{"numerator":0,"denominator":1,"value":0}},"failureExplanations":["The no-answer result was incorrect."],"expectedCitations":[],"actualCitationDetails":[],"modelCitationChunkIds":[],"modelClaimedSufficientEvidence":true,"answerDisposition":"Accepted","pipelineRejection":null}""";
        private const string CatalogJson = """{"evaluationClock":"2026-01-15T12:00:00+00:00","cases":[{"id":"q7","question":"Question q7","category":"no-answer","jurisdiction":"US","planType":"Commercial","expectedBehavior":{"id":"q7"},"scored":true,"reason":null,"expectedCitations":[],"expectedSufficientEvidence":false}],"summary":{"totalCases":1,"scoredCases":0,"unscoredCases":0,"emptyRelevanceSetCases":1,"passedCases":0,"passRate":null,"sufficientEvidenceAccuracy":null,"citationAccuracy":null,"retrievalHitRate":null,"averageLatency":null,"averageEstimatedCost":null,"costDescription":"Estimated local cost.","metrics":{"evidenceAccuracy":{"numerator":0,"denominator":0,"value":null},"citationCorrectness":{"numerator":0,"denominator":0,"value":null},"retrievalHitRate":{"numerator":0,"denominator":0,"value":null},"recallAt5":{"numerator":0,"denominator":0,"value":null},"noAnswerAccuracy":{"numerator":0,"denominator":0,"value":null},"overallPassRate":{"numerator":0,"denominator":0,"value":null}}}}""";
        private const string RunJson = """{"evaluationClock":"2026-01-15T12:00:00+00:00","results":[{"id":"q7","question":"Question q7","scored":true,"reason":null,"passed":false,"actualAnswer":"Wrong answer","actualCitations":[],"sufficientEvidence":true,"retrievedChunkIds":[],"retrievedChunks":[],"reviewStatus":"NotRequired","humanReviewRequired":false,"observedLatencyMilliseconds":1.25,"estimatedInferenceCost":0.0000741,"costDescription":"Estimated local cost.","metrics":{"evidenceAccuracy":{"numerator":0,"denominator":1,"value":0},"citationCorrectness":{"numerator":0,"denominator":1,"value":0},"retrievalHit":{"numerator":0,"denominator":0,"value":null},"recallAt5":{"numerator":0,"denominator":0,"value":null},"noAnswerAccuracy":{"numerator":0,"denominator":1,"value":0},"overallPassRate":{"numerator":0,"denominator":1,"value":0}},"failureExplanations":["The no-answer result was incorrect."],"expectedCitations":[],"actualCitationDetails":[],"modelCitationChunkIds":[],"modelClaimedSufficientEvidence":true,"answerDisposition":"Accepted","pipelineRejection":null}],"summary":{"totalCases":1,"scoredCases":1,"unscoredCases":0,"emptyRelevanceSetCases":1,"passedCases":0,"passRate":0,"sufficientEvidenceAccuracy":0,"citationAccuracy":0,"retrievalHitRate":null,"averageLatency":1.25,"averageEstimatedCost":0.0000741,"costDescription":"Estimated local cost.","metrics":{"evidenceAccuracy":{"numerator":0,"denominator":1,"value":0},"citationCorrectness":{"numerator":0,"denominator":1,"value":0},"retrievalHitRate":{"numerator":0,"denominator":0,"value":null},"recallAt5":{"numerator":0,"denominator":0,"value":null},"noAnswerAccuracy":{"numerator":0,"denominator":1,"value":0},"overallPassRate":{"numerator":0,"denominator":1,"value":0}}}}""";
    }
}
