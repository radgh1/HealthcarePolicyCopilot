using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Bunit;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using PolicyCopilot.Web.Components.Pages;
using PolicyCopilot.Web.Components.Shared;
using PolicyCopilot.Web.Models;
using PolicyCopilot.Web.Services;
using Xunit;

namespace PolicyCopilot.WebTests;

public sealed class WebUiTests : TestContext
{
    private readonly TestWebHostEnvironment hostEnvironment = new();

    public WebUiTests() => Services.AddSingleton<IWebHostEnvironment>(hostEnvironment);

    [Fact]
    public void StateComponent_DisplaysLoadingEmptyAndErrorStates()
    {
        RenderComponent<UiComponents>(ComponentParameter.CreateParameter(nameof(UiComponents.Loading), true)).Markup.Should().Contain("Loading");
        RenderComponent<UiComponents>(ComponentParameter.CreateParameter(nameof(UiComponents.Empty), true)).Markup.Should().Contain("No records");
        RenderComponent<UiComponents>(ComponentParameter.CreateParameter(nameof(UiComponents.Error), "Network unavailable")).Markup.Should().Contain("Network unavailable");
    }

    [Fact]
    public void Dashboard_DoesNotDisplayAnErrorWhenTheApiSucceeds()
    {
        Services.AddSingleton<IPolicyCopilotApiClient>(new StubApi());

        var cut = RenderComponent<Dashboard>();

        cut.WaitForAssertion(() =>
        {
            cut.Markup.Should().Contain("Documents");
            cut.Markup.Should().NotContain("Unable to load");
        });
    }

    [Fact]
    public void DocumentDetail_DisplaysNumericStatusAndAuditTimestamp()
    {
        Services.AddSingleton<IPolicyCopilotApiClient>(new StubApi());

        var cut = RenderComponent<DocumentDetail>(
            ComponentParameter.CreateParameter(nameof(DocumentDetail.Id), Guid.NewGuid()));

        cut.WaitForAssertion(() => cut.Markup.Should().ContainAll("MRI Policy", "Indexed", "DocumentChunked"));
    }

    [Theory]
    [InlineData(true, "Grounded policy answer", "MRI Policy", true)]
    [InlineData(false, "The indexed policy documents do not contain sufficient evidence", null, false)]
    public void AskPage_DisplaysAnswerEvidenceCitationsAndReviewLink(bool sufficient, string answer, string? citationTitle, bool review)
    {
        Services.AddSingleton<IPolicyCopilotApiClient>(new StubApi(sufficient, answer, citationTitle, review));
        var cut = RenderComponent<Ask>();
        cut.Find("textarea").Change("Should MRI authorization be approved?");
        cut.Find("[data-testid='ask-submit']").Click();
        cut.WaitForAssertion(() => cut.Markup.Should().Contain(answer));
        if (citationTitle is not null) cut.Markup.Should().Contain(citationTitle);
        if (review) cut.Markup.Should().Contain("Open review");
    }

    [Fact]
    public void AskPage_ExperimentalPathNeedsRequestAuthorizationAndCarriesExplicitMemberFacts()
    {
        var api = new StubApi();
        Services.AddSingleton<IPolicyCopilotApiClient>(api);
        var cut = RenderComponent<Ask>();

        cut.Markup.Should().Contain("Local evidence-selection experiment");
        cut.Find("textarea").Change("What reporting deadline applies?");
        cut.Find("#experimental-selection").Change(true);
        cut.Markup.Should().Contain("I explicitly authorize this experimental request to execute");
        cut.Find("#execution-case").Change("C191-A");
        cut.Find("#member-option").Change("Home Therapy option");
        cut.Find("#member-status").Change("Enrolled");
        cut.Find("#authorize-experimental").Change(true);
        cut.Find("[data-testid='ask-submit']").Click();

        cut.WaitForAssertion(() => api.LastAskRequest.Should().NotBeNull());
        api.LastAskRequest!.UseExperimentalEvidenceSelection.Should().BeTrue();
        api.LastAskRequest.AuthorizeExperimentalExecution.Should().BeTrue();
        api.LastAskRequest.ExperimentalExecutionCaseId.Should().Be("C191-A");
        api.LastAskRequest.MemberConditions.Should().ContainSingle()
            .Which.Should().Be(new AskMemberCondition("Home Therapy option", 0));
        cut.Markup.Should().Contain("Application-composed recommendation");
        cut.Markup.Should().Contain("not generated as answer text by the model");
    }

    [Fact]
    public void AskPage_HidesExperimentalControlsOutsideDevelopment()
    {
        hostEnvironment.EnvironmentName = "Production";
        Services.AddSingleton<IPolicyCopilotApiClient>(new StubApi());
        var cut = RenderComponent<Ask>();
        cut.Markup.Should().NotContain("Local evidence-selection experiment");
        cut.Markup.Should().NotContain("authorize-experimental");
    }

    [Fact]
    public void ReviewApproval_RequiresReviewerInformationAndConfirmation()
    {
        Services.AddSingleton<IPolicyCopilotApiClient>(new StubApi());
        var cut = RenderComponent<ReviewDetail>(ComponentParameter.CreateParameter(nameof(ReviewDetail.Id), Guid.NewGuid()));
        cut.WaitForAssertion(() => cut.FindAll("button").Should().Contain(x => x.TextContent.Contains("Approve") && x.HasAttribute("disabled")));
    }

    [Fact]
    public void AskAndDashboard_ExplainWhenPendingAttentionIsCreatedAndCleared()
    {
        Services.AddSingleton<IPolicyCopilotApiClient>(new StubApi());

        var ask = RenderComponent<Ask>();
        ask.Markup.Should().ContainAll("When does a question need human review?", "authorization",
            "even when retrieved evidence is insufficient", "Should this MRI authorization be approved?");

        var dashboard = RenderComponent<Dashboard>();
        dashboard.WaitForAssertion(() => dashboard.Markup.Should().ContainAll(
            "Draft recommendations waiting for an authorized human decision",
            "until an authorized Reviewer or Administrator approves or rejects"));
    }

    [Fact]
    public void TracePage_DisplaysRetrievalUsageLatencyAndAudit()
    {
        Services.AddSingleton<IPolicyCopilotApiClient>(new StubApi());
        var cut = RenderComponent<TraceDetail>(ComponentParameter.CreateParameter(nameof(TraceDetail.Id), Guid.NewGuid()));
        cut.WaitForAssertion(() => cut.Markup.Should().ContainAll("Retrieval", "Usage &amp; latency", "Audit timeline", "MRI Policy", "RetrievalCompleted"));
    }

    [Fact]
    public void EvaluationSummary_CalculatesPassRate()
    {
        var summary = new EvaluationSummary(4, 3, 3d / 4, 1, 1, 1, 2, 0.1m);
        summary.PassRate.Should().Be(0.75);
    }

    [Fact]
    public void CapabilitiesPage_RendersRoleRequirementsDisclaimerAndRuntimeProviders()
    {
        Services.AddSingleton<IPolicyCopilotApiClient>(new StubApi());

        var cut = RenderComponent<Capabilities>();

        cut.WaitForAssertion(() => cut.Markup.Should().ContainAll(
            "Clean Architecture .NET application", "Grounded healthcare-policy question answering",
            "Policy-document RAG pipeline", "Policy analysis orchestration", "Controlled policy-analysis workflow",
            "Human review queue", "AI Trace Viewer", "AI evaluation framework",
            "Asynchronous ingestion and review events", "Azure-ready cloud architecture",
            "Automated Azure delivery pipeline", "Security-conscious AI architecture",
            "synthetic healthcare-policy content", "test-ai-provider", "test-search-provider",
            "test-messaging-provider", "test-event-provider", "test-storage-provider", "test-trace-provider"));
    }

    [Fact]
    public void CapabilityStatuses_AreTypedDistinctAndDoNotPromotePlannedWork()
    {
        var runtime = StubApi.Runtime;
        var capabilities = CapabilityCatalog.Create(runtime);

        capabilities.Single(x => x.Id == "human-review").Status.Should().Be(CapabilityStatus.Operational);
        capabilities.Single(x => x.Id == "rag").Status.Should().Be(CapabilityStatus.LocalSimulation);
        capabilities.Where(x => x.Id is "semantic-kernel" or "events" or "azure" or "devops")
            .Should().OnlyContain(x => x.Status == CapabilityStatus.Planned);

        var operational = RenderComponent<CapabilityStatusBadge>(
            ComponentParameter.CreateParameter(nameof(CapabilityStatusBadge.Status), CapabilityStatus.Operational));
        var planned = RenderComponent<CapabilityStatusBadge>(
            ComponentParameter.CreateParameter(nameof(CapabilityStatusBadge.Status), CapabilityStatus.Planned));
        operational.Markup.Should().Contain("capability-status-operational");
        planned.Markup.Should().Contain("capability-status-planned");
    }

    [Fact]
    public void CapabilitiesPage_LinksImplementedWorkflowsAndProvidesMobileCards()
    {
        Services.AddSingleton<IPolicyCopilotApiClient>(new StubApi());
        var cut = RenderComponent<Capabilities>();

        cut.WaitForAssertion(() =>
        {
            cut.FindAll("a[href='/documents']").Should().NotBeEmpty();
            cut.FindAll("a[href='/ask']").Should().NotBeEmpty();
            cut.FindAll("a[href='/reviews']").Should().NotBeEmpty();
            cut.FindAll("a[href='/traces']").Should().NotBeEmpty();
            cut.FindAll("a[href='/evaluations']").Should().NotBeEmpty();
            cut.FindAll(".capability-mobile-list .capability-card").Count.Should().Be(12);
        });
    }

    [Fact]
    public void CapabilitiesPage_UsesSafeGovernanceLanguageWithoutSecrets()
    {
        Services.AddSingleton<IPolicyCopilotApiClient>(new StubApi());
        var cut = RenderComponent<Capabilities>();

        cut.WaitForAssertion(() =>
        {
            cut.Markup.Should().Contain("HIPAA-aligned design considerations");
            cut.Markup.Should().NotContain("HIPAA compliant");
            cut.Markup.Should().NotContainAny("connection string", "client secret", "API key", "credential=");
        });
    }

    [Fact]
    public void HelpPage_ExplainsPurposePolicyCorpusWorkflowAndLimitations()
    {
        var cut = RenderComponent<Help>();

        cut.Markup.Should().ContainAll("What the application does", "How uploaded policies are organized",
            "Ask Policy searches all eligible uploaded documents", "End-to-end application workflow",
            "Complete human review", "Current local behavior", "Current limitations");
        cut.FindAll(".help-workflow > li").Count.Should().Be(10);
        cut.FindAll("a[href='/documents']").Should().NotBeEmpty();
        cut.FindAll("a[href='/ask']").Should().NotBeEmpty();
        cut.FindAll("a[href='/reviews']").Should().NotBeEmpty();
        cut.FindAll("a[href='/traces']").Should().NotBeEmpty();
        cut.FindAll("a[href='/evaluations']").Should().NotBeEmpty();
    }
}

public sealed class ApiClientTests
{
    [Fact]
    public async Task HandlesSuccessfulDocumentListing() =>
        (await Client(HttpStatusCode.OK, "[]").DocumentsAsync()).IsSuccess.Should().BeTrue();
    [Fact]
    public async Task HandlesValidationProblem() =>
        (await Client(HttpStatusCode.BadRequest, "{\"title\":\"Title is required\"}").DocumentsAsync()).Error.Should().Be("Title is required");
    [Fact]
    public async Task HandlesNetworkFailure()
    {
        var client = new PolicyCopilotApiClient(new HttpClient(new ThrowingHandler()) { BaseAddress = new("http://local") });
        (await client.DocumentsAsync()).Error.Should().StartWith("The API is unavailable");
    }
    private static PolicyCopilotApiClient Client(HttpStatusCode code, string body) => new(new HttpClient(new ResponseHandler(code, body)) { BaseAddress = new("http://local") });
    private sealed class ResponseHandler(HttpStatusCode code, string body) : HttpMessageHandler { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") }); }
    private sealed class ThrowingHandler : HttpMessageHandler { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => throw new HttpRequestException("offline"); }
}

file sealed class StubApi(bool sufficient = true, string answer = "Grounded policy answer", string? citationTitle = "MRI Policy", bool review = false) : IPolicyCopilotApiClient
{
    private readonly Guid id = Guid.NewGuid();
    public AskRequest? LastAskRequest { get; private set; }
    internal static SystemStatus Runtime { get; } = new("1.2.3", "Test", "Healthy", "test-ai-provider",
        "test-search-provider", "test-storage-provider", "test-messaging-provider", "test-event-provider",
        "test-trace-provider", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 1, 2, 0);
    public Task<ApiResult<QuestionResponse>> AskAsync(AskRequest request, CancellationToken ct = default) { LastAskRequest = request; CitationItem[] c = citationTitle is null ? [] : [new CitationItem(Guid.NewGuid(), citationTitle, "Coverage", 1, "chunk", 0, "Six weeks required")]; return Task.FromResult(ApiResult<QuestionResponse>.Success(new(id, answer, sufficient, "High", c, [], review ? Guid.NewGuid() : null, new("local", "1", "v1"), new(1, 1, 0), new(1, 1, 2), "c") { AnswerOrigin = "ApplicationComposed" })); }
    public Task<ApiResult<ReviewItem>> ReviewAsync(Guid x, CancellationToken ct = default) => Task.FromResult(ApiResult<ReviewItem>.Success(new(x, id, "Review MRI", "DRAFT ONLY", [], [], [], 0, DateTimeOffset.UtcNow, null, null, null, null)));
    public Task<ApiResult<System.Text.Json.JsonElement>> TraceAsync(Guid x, CancellationToken ct = default) => Task.FromResult(ApiResult<System.Text.Json.JsonElement>.Success(System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>("""{"summary":{"question":"MRI?","correlationId":"c"},"pipeline":["Request received"],"request":{"userId":"u"},"retrieval":{"provider":"local","results":[{"rank":1,"documentTitle":"MRI Policy","contentPreview":"criteria"}]},"model":{"name":"local"},"validation":{"sufficientEvidence":true},"usage":{"totalLatency":2},"audit":[{"action":"RetrievalCompleted","occurredAt":"2026-07-21T12:00:00Z","details":"RetrievedChunkCount=1"}]}""")));
    public Task<ApiResult<System.Text.Json.JsonElement>> HealthAsync(CancellationToken ct = default) => Fail<System.Text.Json.JsonElement>(); public Task<ApiResult<DashboardSummary>> DashboardAsync(CancellationToken ct = default) => Task.FromResult(ApiResult<DashboardSummary>.Success(new(1, 2, 3, 0, 0, 0, 4, 0.0001m, [], [], [], System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>("{}")))); public Task<ApiResult<DocumentItem[]>> DocumentsAsync(CancellationToken ct = default) => Fail<DocumentItem[]>(); public Task<ApiResult<System.Text.Json.JsonElement>> DocumentAsync(Guid id, CancellationToken ct = default) => Task.FromResult(ApiResult<System.Text.Json.JsonElement>.Success(System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>($$"""{"document":{"id":"{{id}}","title":"MRI Policy","status":1,"jurisdiction":"GA","planType":"Commercial"},"chunkCount":1,"chunks":[{"chunkIndex":0,"section":"Coverage","content":"Six weeks required."}],"auditEvents":[{"action":"DocumentChunked","occurredAt":"2026-07-21T12:00:00Z","details":"ChunkCount=1"}]}"""))); public Task<ApiResult<UploadResult>> UploadAsync(Stream f, string n, string t, string j, string p, DateOnly? e, DateOnly? ex, string c, CancellationToken ct = default, bool syntheticForDevelopment = false) => Fail<UploadResult>(); public Task<ApiResult<System.Text.Json.JsonElement>> QuestionAsync(Guid x, CancellationToken ct = default) => Fail<System.Text.Json.JsonElement>(); public Task<ApiResult<ReviewItem[]>> ReviewsAsync(CancellationToken ct = default) => Task.FromResult(ApiResult<ReviewItem[]>.Success([])); public Task<ApiResult<ReviewItem>> DecideAsync(Guid i, bool a, ReviewDecision d, CancellationToken ct = default) => Fail<ReviewItem>(); public Task<ApiResult<TraceSummary[]>> TracesAsync(CancellationToken ct = default) => Fail<TraceSummary[]>(); public Task<ApiResult<EvaluationEnvelope>> EvaluationsAsync(CancellationToken ct = default) => Fail<EvaluationEnvelope>(); public Task<ApiResult<EvaluationExecutionEnvelope>> RunEvaluationsAsync(CancellationToken ct = default) => Fail<EvaluationExecutionEnvelope>(); public Task<ApiResult<EvaluationResultCase>> RunEvaluationAsync(string id, CancellationToken ct = default) => Fail<EvaluationResultCase>(); public Task<ApiResult<SystemStatus>> SystemStatusAsync(CancellationToken ct = default) => Task.FromResult(ApiResult<SystemStatus>.Success(Runtime)); static Task<ApiResult<T>> Fail<T>() => Task.FromResult(ApiResult<T>.Failure("unused"));
}

internal sealed class TestWebHostEnvironment : IWebHostEnvironment
{
    public string ApplicationName { get; set; } = "PolicyCopilot.WebTests";
    public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    public string WebRootPath { get; set; } = Environment.CurrentDirectory;
    public string EnvironmentName { get; set; } = "Development";
    public string ContentRootPath { get; set; } = Environment.CurrentDirectory;
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
