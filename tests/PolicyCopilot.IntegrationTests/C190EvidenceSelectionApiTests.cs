using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.IntegrationTests;

public sealed class C190EvidenceSelectionApiTests
{
    private static readonly JsonSerializerOptions RequestJson = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task RetainedC189SelectionsReplayThroughTheApplicationWithoutNewInference()
    {
        var replay = LoadC189ReplayCases();
        var search = new HistoricalReplaySearch(replay);
        var provider = new HistoricalReplayProvider(replay);
        using var factory = new EvidenceSelectionApiFactory(true, provider, search);
        using var client = factory.CreateClient();

        Assert.Equal(0, provider.Invocations);
        foreach (var item in replay)
        {
            var response = await client.PostAsJsonAsync("/api/questions", new
            {
                question = item.Question,
                userId = "C190-historical-replay",
                correlationId = "C190-replay-" + item.CaseId,
                jurisdiction = item.Jurisdiction,
                planType = item.PlanType,
                useExperimentalEvidenceSelection = true,
                authorizeExperimentalExecution = true,
                memberConditions = item.MemberConditions
            }, RequestJson);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("ApplicationComposed", body.GetProperty("answerOrigin").GetString());
            Assert.Equal("C189RecordedResponseReplay",
                body.GetProperty("evidenceSelection").GetProperty("executedProvider").GetString());
            Assert.Equal("HistoricalResponseReplay",
                body.GetProperty("evidenceSelection").GetProperty("responseOrigin").GetString());

            AssertHistoricalOutcome(item, body);

            var reviewId = body.GetProperty("reviewId").GetGuid();
            var reviewResponse = await client.GetAsync($"/api/reviews/{reviewId}");
            Assert.Equal(HttpStatusCode.OK, reviewResponse.StatusCode);
            var review = await reviewResponse.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal((int)ReviewStatus.Pending, review.GetProperty("reviewStatus").GetInt32());
            Assert.True(review.GetProperty("reviewerId").ValueKind is JsonValueKind.Null);

            var traceResponse = await client.GetAsync($"/api/traces/{body.GetProperty("questionId").GetGuid()}");
            Assert.Equal(HttpStatusCode.OK, traceResponse.StatusCode);
            var trace = await traceResponse.Content.ReadFromJsonAsync<JsonElement>();
            Assert.DoesNotContain("Language-model call started",
                trace.GetProperty("pipeline").ToString(), StringComparison.Ordinal);
            Assert.Equal("ApplicationComposed", trace.GetProperty("answer").GetProperty("origin").GetString());
            Assert.Contains("process-local", trace.GetProperty("review").GetProperty("persistence").GetString(),
                StringComparison.OrdinalIgnoreCase);
            Assert.True(trace.GetProperty("review").GetProperty("recordCreated").GetBoolean());
            Assert.True(trace.GetProperty("review").GetProperty("currentRecordFound").GetBoolean());
            Assert.True(trace.GetProperty("review").GetProperty("pendingReviewStatus").GetBoolean());
            Assert.Equal(JsonValueKind.Null, trace.GetProperty("review").GetProperty("finalReviewerDecision").ValueKind);
            Assert.Equal("HistoricalReplayNotReattached",
                trace.GetProperty("selection").GetProperty("requestLedgerReceipt").GetString());
            Assert.False(trace.TryGetProperty("rawProviderResponse", out _));
            Assert.Equal(item.SelectedChunkIds,
                trace.GetProperty("selection").GetProperty("originalSelectedEvidenceIds")
                    .EnumerateArray().Select(value => value.GetString()!).ToArray());
            if (item.CaseId.Split('-')[1] == "C")
            {
                var riderId = item.Evidence.Single(hit => hit.Chunk.DocumentTitle.Contains("Rider", StringComparison.Ordinal)).Chunk.Id;
                var baseId = item.Evidence.Single(hit => hit.Chunk.DocumentTitle.Contains("Base Standard", StringComparison.Ordinal)).Chunk.Id;
                Assert.Equal([riderId], trace.GetProperty("selection").GetProperty("governingEvidenceIds")
                    .EnumerateArray().Select(value => value.GetString()).ToArray());
                Assert.Equal([baseId], trace.GetProperty("selection").GetProperty("supportingEvidenceIds")
                    .EnumerateArray().Select(value => value.GetString()).ToArray());
                Assert.Equal(1, trace.GetProperty("validation").GetProperty("precedenceFindings").GetArrayLength());
            }
            else if (item.CaseId.Split('-')[1] == "D")
            {
                Assert.Empty(trace.GetProperty("selection").GetProperty("governingEvidenceIds").EnumerateArray());
                Assert.Equal(2, trace.GetProperty("selection").GetProperty("supportingEvidenceIds").GetArrayLength());
            }
        }

        Assert.Equal(5, provider.Invocations);
        var reviews = await client.GetFromJsonAsync<JsonElement[]>("/api/reviews");
        Assert.Equal(5, reviews!.Length);
    }

    [Fact]
    public async Task SyntheticDocumentIngestionAndGatedQuestionsCreateAnswersReviewsAndAccurateTraces()
    {
        var provider = new SelectAllEvidenceTestProvider();
        using var factory = new EvidenceSelectionApiFactory(true, provider);
        using var client = factory.CreateClient();
        Assert.Equal(0, provider.Invocations);

        await UploadSynthetic(client, "marlowe-ultrasound.txt", "Marlowe Diagnostic Ultrasound Policy",
            "Marlowe diagnostic ultrasound policy: Outpatient diagnostic ultrasound is covered for up to two sessions per calendar year when ordered by a treating clinician.",
            "Marlowe-State", "Marlowe-Choice");
        await UploadSynthetic(client, "juniper-infusion-visits.txt", "Juniper Home Infusion Standard",
            "Juniper home infusion policy: A home infusion episode may include up to four nursing visits per week for medication administration.",
            "Juniper-State", "Juniper-Select");
        await UploadSynthetic(client, "juniper-infusion-authorization.txt", "Juniper Home Infusion Authorization Addendum",
            "Juniper home infusion authorization addendum: Home infusion episodes require prior authorization before the first nursing visit.",
            "Juniper-State", "Juniper-Select");
        await UploadSynthetic(client, "aster-home-base.txt", "Aster Home Rehabilitation Base Standard",
            "For urgent home rehabilitation, the member or representative must report the service within 24 hours after the service begins. This base standard remains in force unless a supplemental rider changes a specific reporting requirement.",
            "Aster-State", "Aster-Choice");
        await UploadSynthetic(client, "aster-home-rider.txt", "Aster Home Therapy Rider",
            "Scope: This fictional rider applies only to home rehabilitation for members enrolled in the Home Therapy option. For home rehabilitation, this Aster Home Therapy Rider supersedes the Aster Home Rehabilitation Base Standard and changes the reporting deadline to 48 hours after service begins. Every other base requirement continues unchanged.",
            "Aster-State", "Aster-Choice");
        await UploadSynthetic(client, "kestrel-mri-standard.txt", "Kestrel Outpatient MRI Standard",
            "Kestrel outpatient MRI policy: Outpatient MRI is covered for diagnostic imaging when ordered by a treating clinician.",
            "Kestrel-State", "Kestrel-Choice");
        await UploadSynthetic(client, "kestrel-mri-exclusion.txt", "Kestrel Outpatient MRI Exclusion",
            "Kestrel outpatient MRI exclusion: Outpatient MRI is prohibited for diagnostic imaging when ordered by a treating clinician.",
            "Kestrel-State", "Kestrel-Choice");
        await UploadSynthetic(client, "oriole-mobility.txt", "Oriole Mobility Equipment Policy",
            "Mobility equipment may be covered when used during outpatient rehabilitation.",
            "Oriole-State", "Oriole-Choice");

        var uploadedDocuments = await client.GetFromJsonAsync<JsonElement[]>("/api/documents");
        Assert.Equal(8, uploadedDocuments!.Length);
        Assert.All(uploadedDocuments, document => Assert.True(document.GetProperty("isSyntheticData").GetBoolean()));

        var ultrasound = await AskExperimental(client,
            "How many outpatient diagnostic ultrasound sessions does Marlowe cover each calendar year?",
            "Marlowe-State", "Marlowe-Choice");
        Assert.True(ultrasound.GetProperty("sufficientEvidence").GetBoolean());
        Assert.Contains("two sessions per calendar year", ultrasound.GetProperty("answer").GetString(),
            StringComparison.OrdinalIgnoreCase);

        var infusion = await AskExperimental(client,
            "What visit schedule applies to Juniper home infusion and when is prior authorization required?",
            "Juniper-State", "Juniper-Select");
        Assert.True(infusion.GetProperty("sufficientEvidence").GetBoolean());
        Assert.Contains("four nursing visits per week", infusion.GetProperty("answer").GetString(),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("before the first nursing visit", infusion.GetProperty("answer").GetString(),
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, infusion.GetProperty("citations").GetArrayLength());

        var rider = await AskExperimental(client,
            "What reporting deadline applies to urgent home rehabilitation for a member enrolled in the Home Therapy option?",
            "Aster-State", "Aster-Choice", [new ExplicitMemberCondition("Home Therapy option", ExplicitMemberConditionStatus.Enrolled)]);
        Assert.True(rider.GetProperty("sufficientEvidence").GetBoolean());
        Assert.Contains("48 hours", rider.GetProperty("answer").GetString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("24 hours", rider.GetProperty("answer").GetString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, rider.GetProperty("citations").GetArrayLength());

        var mri = await AskExperimental(client,
            "Is outpatient MRI covered for diagnostic imaging in the Kestrel plan?",
            "Kestrel-State", "Kestrel-Choice");
        Assert.False(mri.GetProperty("sufficientEvidence").GetBoolean());
        Assert.Equal(2, mri.GetProperty("citations").GetArrayLength());
        Assert.Contains("conflict", mri.GetProperty("answer").GetString(), StringComparison.OrdinalIgnoreCase);

        var irrelevant = await AskExperimental(client, "What rule applies to telescope equipment rental?",
            "Oriole-State", "Oriole-Choice");
        Assert.False(irrelevant.GetProperty("sufficientEvidence").GetBoolean());
        Assert.Empty(irrelevant.GetProperty("citations").EnumerateArray());

        foreach (var response in new[] { ultrasound, infusion, rider, mri, irrelevant })
        {
            Assert.Equal("ApplicationComposed", response.GetProperty("answerOrigin").GetString());
            Assert.NotEqual(Guid.Empty, response.GetProperty("reviewId").GetGuid());
            var questionId = response.GetProperty("questionId").GetGuid();
            var traceResponse = await client.GetAsync($"/api/traces/{questionId}");
            var trace = await traceResponse.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("IndependentValidationCompleted", trace.GetProperty("pipeline")[3].GetString());
            Assert.Equal("TestDouble", trace.GetProperty("selection").GetProperty("responseOrigin").GetString());
            Assert.Equal("TestDoubleNotApplicable", trace.GetProperty("selection").GetProperty("requestLedgerReceipt").GetString());
            Assert.True(trace.GetProperty("review").GetProperty("recordCreated").GetBoolean());
            Assert.True(trace.GetProperty("review").GetProperty("currentRecordFound").GetBoolean());
            Assert.True(trace.GetProperty("review").GetProperty("pendingReviewStatus").GetBoolean());
            Assert.Equal(JsonValueKind.Null, trace.GetProperty("review").GetProperty("finalReviewerDecision").ValueKind);
            Assert.Equal("Supported".Equals(trace.GetProperty("validation").GetProperty("disposition").GetString()),
                response.GetProperty("sufficientEvidence").GetBoolean());
        }

        var reviews = await client.GetFromJsonAsync<JsonElement[]>("/api/reviews");
        Assert.Equal(5, reviews!.Length);
        Assert.All(reviews, review => Assert.Equal((int)ReviewStatus.Pending,
            review.GetProperty("reviewStatus").GetInt32()));
        Assert.Equal(5, provider.Invocations);
    }

    [Fact]
    public async Task DisabledAndUnauthorizedRequestsDoNotInvokeTheSelectionProvider_OrdinaryPathsRemainSeparate()
    {
        var disabledProvider = new SelectAllEvidenceTestProvider();
        using (var disabledFactory = new EvidenceSelectionApiFactory(false, disabledProvider))
        using (var disabledClient = disabledFactory.CreateClient())
        {
            var disabled = await disabledClient.PostAsJsonAsync("/api/questions", ExperimentalRequest("test", authorized: true));
            Assert.Equal(HttpStatusCode.NotFound, disabled.StatusCode);
            Assert.Equal(0, disabledProvider.Invocations);
        }

        var enabledProvider = new SelectAllEvidenceTestProvider();
        using var enabledFactory = new EvidenceSelectionApiFactory(true, enabledProvider);
        using var enabledClient = enabledFactory.CreateClient();
        var unauthorized = await enabledClient.PostAsJsonAsync("/api/questions", ExperimentalRequest("test", authorized: false));
        Assert.Equal(HttpStatusCode.Forbidden, unauthorized.StatusCode);
        Assert.Equal(0, enabledProvider.Invocations);

        var nonDevelopmentProvider = new SelectAllEvidenceTestProvider();
        using (var nonDevelopmentFactory = new EvidenceSelectionApiFactory(true, nonDevelopmentProvider,
                   environment: "Production"))
        using (var nonDevelopmentClient = nonDevelopmentFactory.CreateClient())
        {
            var nonDevelopment = await nonDevelopmentClient.PostAsJsonAsync("/api/questions",
                ExperimentalRequest("test", authorized: true));
            Assert.Equal(HttpStatusCode.NotFound, nonDevelopment.StatusCode);
            Assert.Equal(0, nonDevelopmentProvider.Invocations);
        }

        var ordinary = await enabledClient.PostAsJsonAsync("/api/questions", new
        {
            question = "What coverage rules are available?",
            userId = "C190-ordinary-path",
            correlationId = "C190-ordinary-path",
            jurisdiction = "US",
            planType = "Commercial"
        });
        Assert.Equal(HttpStatusCode.OK, ordinary.StatusCode);
        Assert.Equal(0, enabledProvider.Invocations);

        var evaluations = await enabledClient.PostAsync("/api/evaluations/run", null);
        Assert.Equal(HttpStatusCode.OK, evaluations.StatusCode);
        Assert.Equal(0, enabledProvider.Invocations);
    }

    [Fact]
    public async Task UnavailableProviderFailsClosedAndCreatesAnActualPendingReviewRecord()
    {
        var provider = new UnavailableTestProvider();
        using var factory = new EvidenceSelectionApiFactory(true, provider);
        using var client = factory.CreateClient();
        await UploadSynthetic(client, "unavailable-test.txt", "Lark Diagnostic Test Policy",
            "Lark diagnostic test policy: One diagnostic test is allowed when ordered by a treating clinician.",
            "Lark-State", "Lark-Choice");

        var response = await AskExperimental(client,
            "How many diagnostic tests are allowed under the Lark policy?", "Lark-State", "Lark-Choice");
        Assert.False(response.GetProperty("sufficientEvidence").GetBoolean());
        Assert.Empty(response.GetProperty("citations").EnumerateArray());
        Assert.Contains("No governing-policy answer", response.GetProperty("answer").GetString(),
            StringComparison.Ordinal);
        Assert.Equal(1, provider.Invocations);

        var reviewId = response.GetProperty("reviewId").GetGuid();
        var review = await client.GetFromJsonAsync<JsonElement>($"/api/reviews/{reviewId}");
        Assert.Equal((int)ReviewStatus.Pending, review.GetProperty("reviewStatus").GetInt32());

        var trace = await client.GetFromJsonAsync<JsonElement>(
            $"/api/traces/{response.GetProperty("questionId").GetGuid()}");
        Assert.Equal("SelectionProviderNotObserved", trace.GetProperty("pipeline")[2].GetString());
        Assert.Equal("IndependentValidationNotRun", trace.GetProperty("pipeline")[3].GetString());
        Assert.Equal("NoProviderResponse", trace.GetProperty("selection").GetProperty("responseOrigin").GetString());
        Assert.Equal("NoGenerationRequest", trace.GetProperty("selection").GetProperty("requestLedgerReceipt").GetString());
        Assert.Equal("ProviderUnavailableOrAuthorizationExhausted",
            trace.GetProperty("validation").GetProperty("failureOrAbstentionReason").GetString());
        Assert.True(trace.GetProperty("review").GetProperty("recordCreated").GetBoolean());
        Assert.True(trace.GetProperty("review").GetProperty("currentRecordFound").GetBoolean());
        Assert.True(trace.GetProperty("review").GetProperty("pendingReviewStatus").GetBoolean());
        Assert.Equal(JsonValueKind.Null, trace.GetProperty("review").GetProperty("finalReviewerDecision").ValueKind);
    }

    [Fact]
    public async Task ReceiptAttachmentFailureLeavesOnlyASafePendingPlaceholder()
    {
        var replay = LoadC189ReplayCases();
        var item = replay.Single(value => value.CaseId.Split('-')[1] == "A");
        var provider = new ReceiptAttachmentFailureProvider(item);
        using var factory = new EvidenceSelectionApiFactory(true, provider, new HistoricalReplaySearch(replay));
        using var client = factory.CreateClient();

        var response = await AskExperimental(client, item.Question, item.Jurisdiction, item.PlanType,
            item.MemberConditions);
        Assert.False(response.GetProperty("sufficientEvidence").GetBoolean());
        Assert.Empty(response.GetProperty("citations").EnumerateArray());
        Assert.Contains("could not persist its execution receipt", response.GetProperty("answer").GetString(),
            StringComparison.OrdinalIgnoreCase);

        var reviewId = response.GetProperty("reviewId").GetGuid();
        var review = await client.GetFromJsonAsync<JsonElement>($"/api/reviews/{reviewId}");
        Assert.Equal((int)ReviewStatus.Pending, review.GetProperty("reviewStatus").GetInt32());
        Assert.Empty(review.GetProperty("supportingCitations").EnumerateArray());
        Assert.Contains("do not act", review.GetProperty("recommendation").GetString(),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ExecutionReceiptPending",
            review.GetProperty("riskFlags").EnumerateArray().Select(value => value.GetString()));

        var trace = await client.GetFromJsonAsync<JsonElement>(
            $"/api/traces/{response.GetProperty("questionId").GetGuid()}");
        Assert.Equal("AttachFailed", trace.GetProperty("selection").GetProperty("requestLedgerReceipt").GetString());
        Assert.Equal("RequestLedgerPipelineReceiptFailed",
            trace.GetProperty("validation").GetProperty("failureOrAbstentionReason").GetString());
        Assert.True(trace.GetProperty("review").GetProperty("recordCreated").GetBoolean());
        Assert.True(trace.GetProperty("review").GetProperty("currentRecordFound").GetBoolean());
    }

    [Fact]
    public async Task ExecutionPlanRejectsCallerIntentForAnUnlistedQuestionBeforeProviderInvocation()
    {
        var provider = new SelectAllEvidenceTestProvider();
        using var factory = new EvidenceSelectionApiFactory(true, provider,
            executionPlan: new RejectingEvidenceSelectionExecutionPlan());
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/questions", new
        {
            question = "An unlisted question",
            userId = "C191-unauthorized",
            correlationId = "C191-unauthorized",
            jurisdiction = "State-A",
            planType = "Plan-A",
            useExperimentalEvidenceSelection = true,
            authorizeExperimentalExecution = true,
            experimentalExecutionCaseId = "CASE-UNKNOWN"
        }, RequestJson);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, provider.Invocations);
    }

    private static async Task<JsonElement> AskExperimental(HttpClient client, string question,
        string jurisdiction, string planType, IReadOnlyList<ExplicitMemberCondition>? memberConditions = null)
    {
        var response = await client.PostAsJsonAsync("/api/questions", new
        {
            question,
            userId = "C190-synthetic-integration",
            correlationId = "C190-api-" + Guid.NewGuid().ToString("N"),
            jurisdiction,
            planType,
            useExperimentalEvidenceSelection = true,
            authorizeExperimentalExecution = true,
            memberConditions
        }, RequestJson);
        var responseBody = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK,
            $"Experimental question failed with {(int)response.StatusCode}: {responseBody}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task UploadSynthetic(HttpClient client, string fileName, string title, string text,
        string jurisdiction, string planType)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(text));
        file.Headers.ContentType = new("text/plain");
        form.Add(file, "File", fileName);
        form.Add(new StringContent(title), "Title");
        form.Add(new StringContent(jurisdiction), "Jurisdiction");
        form.Add(new StringContent(planType), "PlanType");
        form.Add(new StringContent("2025-01-01"), "EffectiveDate");
        form.Add(new StringContent("true"), "SyntheticForDevelopment");
        using var response = await client.PostAsync("/api/documents", form);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static object ExperimentalRequest(string question, bool authorized) => new
    {
        question,
        userId = "C190-gate-check",
        correlationId = "C190-gate-check",
        jurisdiction = "US",
        planType = "Commercial",
        useExperimentalEvidenceSelection = true,
        authorizeExperimentalExecution = authorized
    };

    private static void AssertHistoricalOutcome(ReplayCase item, JsonElement body)
    {
        var answer = body.GetProperty("answer").GetString()!;
        var sufficient = body.GetProperty("sufficientEvidence").GetBoolean();
        var citations = body.GetProperty("citations");
        switch (item.CaseId.Split('-')[1])
        {
            case "A":
                Assert.True(sufficient);
                Assert.Contains("two sessions per calendar year", answer, StringComparison.OrdinalIgnoreCase);
                break;
            case "B":
                Assert.True(sufficient);
                Assert.Contains("four nursing visits per week", answer, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("before the first nursing visit", answer, StringComparison.OrdinalIgnoreCase);
                Assert.Equal(2, citations.GetArrayLength());
                break;
            case "C":
                Assert.True(sufficient);
                Assert.Contains("48 hours", answer, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("supersedes", answer, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("24 hours", answer, StringComparison.OrdinalIgnoreCase);
                Assert.Equal(2, citations.GetArrayLength());
                break;
            case "D":
                Assert.False(sufficient);
                Assert.Equal(2, citations.GetArrayLength());
                Assert.Contains("conflict", answer, StringComparison.OrdinalIgnoreCase);
                break;
            case "E":
                Assert.False(sufficient);
                Assert.Empty(citations.EnumerateArray());
                Assert.Single(item.SelectedChunkIds);
                Assert.False(item.ModelCorrectlyAbstained);
                Assert.Contains((int)GroundedProposalValidationReason.EvidenceDoesNotMatchQuestionScope,
                    body.GetProperty("evidenceSelection").GetProperty("validationFindings")
                        .EnumerateArray().Select(value => value.GetInt32()));
                break;
            default:
                throw new InvalidOperationException($"Unexpected historical C189 case {item.CaseId}.");
        }
    }

    private static IReadOnlyList<ReplayCase> LoadC189ReplayCases()
    {
        var repoRoot = FindRepositoryRoot();
        var evidenceRoot = Path.Combine(repoRoot, "results", "reviews", "CODEXPROMPT189-evidence");
        using var actualJson = JsonDocument.Parse(File.ReadAllText(Path.Combine(evidenceRoot, "actual-pilot-summary.json")));
        using var frozenJson = JsonDocument.Parse(File.ReadAllText(Path.Combine(evidenceRoot, "frozen-cases.json")));
        var actualRoot = actualJson.RootElement;
        var frozenById = frozenJson.RootElement.GetProperty("cases").EnumerateArray()
            .ToDictionary(item => item.GetProperty("caseId").GetString()!, StringComparer.Ordinal);
        var modelName = actualRoot.GetProperty("modelName").GetString()!;
        var replay = new List<ReplayCase>();
        foreach (var item in actualRoot.GetProperty("cases").EnumerateArray())
        {
            var id = item.GetProperty("caseId").GetString()!;
            var frozen = frozenById[id];
            var evidence = item.GetProperty("retrievedApplicableEvidence").EnumerateArray()
                .Select(hit =>
                {
                    var chunk = JsonSerializer.Deserialize<PolicyChunk>(hit.GetProperty("chunk").GetRawText(),
                        new JsonSerializerOptions(JsonSerializerDefaults.Web))! with { IsSyntheticData = true };
                    var terms = hit.GetProperty("matchedTerms").EnumerateArray().Select(term => term.GetString()!).ToArray();
                    return new PolicySearchResult(chunk, hit.GetProperty("score").GetDouble(), terms);
                }).ToArray();
            var idMap = item.GetProperty("evidenceIdMapping").EnumerateArray()
                .ToDictionary(entry => entry.GetProperty("evidenceId").GetString()!,
                    entry => entry.GetProperty("originalChunkId").GetString()!, StringComparer.Ordinal);
            var selectionIds = item.GetProperty("selectedEvidenceIds").EnumerateArray()
                .Select(value => value.GetString()!).ToArray();
            var selectedChunks = selectionIds.Select(selectionId => idMap[selectionId]).ToArray();
            using var recordedPrompt = JsonDocument.Parse(item.GetProperty("userPrompt").GetString()!);
            var memberConditions = recordedPrompt.RootElement.GetProperty("applicability")
                .GetProperty("memberConditions").EnumerateArray().Select(condition =>
                new ExplicitMemberCondition(condition.GetProperty("optionName").GetString()!,
                    Enum.Parse<ExplicitMemberConditionStatus>(condition.GetProperty("status").GetString()!, true))).ToArray();
            replay.Add(new ReplayCase(id, item.GetProperty("question").GetString()!,
                frozen.GetProperty("jurisdiction").GetString()!, frozen.GetProperty("planType").GetString()!,
                evidence, selectionIds, selectedChunks, memberConditions,
                item.GetProperty("correctAbstention").GetBoolean(), modelName,
                item.TryGetProperty("providerReportedPromptTokens", out var input) && input.ValueKind == JsonValueKind.Number
                    ? input.GetInt32() : null,
                item.TryGetProperty("providerReportedOutputTokens", out var output) && output.ValueKind == JsonValueKind.Number
                    ? output.GetInt32() : null));
        }
        return replay;
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var evidence = Path.Combine(directory.FullName, "results", "reviews", "CODEXPROMPT189-evidence", "actual-pilot-summary.json");
            if (File.Exists(evidence))
                return directory.FullName;
        }
        throw new DirectoryNotFoundException("The committed C189 historical evidence was not found from the test output directory.");
    }

    private sealed record ReplayCase(string CaseId, string Question, string Jurisdiction, string PlanType,
        IReadOnlyList<PolicySearchResult> Evidence, IReadOnlyList<string> SelectedEvidenceIds,
        IReadOnlyList<string> SelectedChunkIds, IReadOnlyList<ExplicitMemberCondition> MemberConditions,
        bool ModelCorrectlyAbstained, string ModelName, int? InputTokens, int? OutputTokens);

    private sealed class HistoricalReplaySearch(IReadOnlyList<ReplayCase> replay) : IPolicySearchService
    {
        public Task<IReadOnlyList<PolicySearchResult>> SearchAsync(PolicySearchRequest request,
            CancellationToken cancellationToken)
        {
            var item = replay.Single(value => value.Question == request.Question);
            return Task.FromResult(item.Evidence);
        }
    }

    private sealed class HistoricalReplayProvider(IReadOnlyList<ReplayCase> replay) : IEvidenceSelectionResponseProvider
    {
        public int Invocations { get; private set; }
        public string ProviderName => "C189RecordedResponseReplay";

        public Task<EvidenceSelectionProviderResponse> SelectAsync(EvidenceSelectionProviderRequest request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Invocations++;
            var item = replay.Single(value => value.Question == request.Question);
            Assert.Equal(item.Evidence.Select(hit => hit.Chunk.Id).ToArray(),
                request.Candidates.Select(candidate => candidate.Evidence.Chunk.Id).ToArray());
            Assert.Equal(item.SelectedChunkIds,
                item.SelectedEvidenceIds.Select(id => request.Candidates.Single(candidate => candidate.EvidenceId == id)
                    .Evidence.Chunk.Id).ToArray());
            return Task.FromResult(new EvidenceSelectionProviderResponse(item.SelectedEvidenceIds,
                "OllamaLocal", "C189RecordedResponseReplay", item.ModelName, item.ModelName,
                "hcp-policy-evidence-selection-v1", "HistoricalResponseReplay", item.InputTokens,
                item.OutputTokens, 1));
        }
    }

    private sealed class SelectAllEvidenceTestProvider : IEvidenceSelectionResponseProvider
    {
        public int Invocations { get; private set; }
        public string ProviderName => "TestDouble";

        public Task<EvidenceSelectionProviderResponse> SelectAsync(EvidenceSelectionProviderRequest request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Invocations++;
            return Task.FromResult(new EvidenceSelectionProviderResponse(
                request.Candidates.Select(candidate => candidate.EvidenceId).ToArray(),
                "TestDouble", "TestDouble", "selection-test-double-v1", "test-double/v1",
                "hcp-policy-evidence-selection-v1", "TestDouble", null, null, 1));
        }
    }

    private sealed class UnavailableTestProvider : IEvidenceSelectionResponseProvider
    {
        public int Invocations { get; private set; }
        public string ProviderName => "UnavailableTestDouble";

        public Task<EvidenceSelectionProviderResponse> SelectAsync(EvidenceSelectionProviderRequest request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Invocations++;
            return Task.FromException<EvidenceSelectionProviderResponse>(
                new EvidenceSelectionProviderUnavailableException("The test provider is intentionally unavailable."));
        }
    }

    private sealed class ReceiptAttachmentFailureProvider(ReplayCase item) :
        IEvidenceSelectionResponseProvider, IEvidenceSelectionPipelineReceiptWriter
    {
        public string ProviderName => "ReceiptFailureTestDouble";

        public Task<EvidenceSelectionProviderResponse> SelectAsync(EvidenceSelectionProviderRequest request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new EvidenceSelectionProviderResponse(item.SelectedEvidenceIds,
                "ReceiptFailureTestDouble", "ReceiptFailureTestDouble", "selection-test-double-v1",
                "test-double/v1", "hcp-policy-evidence-selection-v1", "TestDouble", null, null, 1,
                "receipt-failure-test-request"));
        }

        public void AttachPipelineResult(EvidenceSelectionProviderResponse response,
            EvidenceSelectionPipelineReceipt receipt) =>
            throw new IOException("The test ledger receipt attachment is intentionally unavailable.");
    }

    private sealed class RejectingEvidenceSelectionExecutionPlan : IEvidenceSelectionExecutionPlan
    {
        public EvidenceSelectionExecutionAuthorization Authorize(bool operatorIntent,
            EvaluatePolicyQuestionRequest request) =>
            new(false, null, "RequestIsOutsideTheOwnerApprovedExecutionPlan");

        public bool IsApprovedSyntheticDocument(string title, string jurisdiction, string planType,
            DateOnly? effectiveDate, DateOnly? expirationDate, string contentSha256) => false;
    }

    private sealed class TestEvidenceSelectionExecutionPlan : IEvidenceSelectionExecutionPlan
    {
        public EvidenceSelectionExecutionAuthorization Authorize(bool operatorIntent,
            EvaluatePolicyQuestionRequest request) => operatorIntent
            ? new(true, request.ExperimentalExecutionCaseId ?? "C190-test-double", "IntegrationTestPlan")
            : new(false, null, "OperatorExecutionIntentRequired");

        public bool IsApprovedSyntheticDocument(string title, string jurisdiction, string planType,
            DateOnly? effectiveDate, DateOnly? expirationDate, string contentSha256) => true;
    }

    private sealed class EvidenceSelectionApiFactory(
        bool enabled,
        IEvidenceSelectionResponseProvider provider,
        IPolicySearchService? search = null,
        string environment = "Development",
        IEvidenceSelectionExecutionPlan? executionPlan = null) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Hcp:ExperimentalEvidenceSelection:Enabled"] = enabled.ToString()
                }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IEvidenceSelectionResponseProvider>();
                services.AddSingleton<IEvidenceSelectionResponseProvider>(provider);
                services.RemoveAll<IEvidenceSelectionExecutionPlan>();
                services.AddSingleton(executionPlan ?? new TestEvidenceSelectionExecutionPlan());
                if (search is not null)
                {
                    services.RemoveAll<IPolicySearchService>();
                    services.AddSingleton(search);
                }
            });
        }
    }
}
