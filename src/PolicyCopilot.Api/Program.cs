using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PolicyCopilot.Api.Contracts;
using PolicyCopilot.Api.Swagger;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.UseCases;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Exceptions;
using PolicyCopilot.Domain.Models;
using PolicyCopilot.Infrastructure.DependencyInjection;
using PolicyCopilot.Infrastructure.Configuration;
using PolicyCopilot.Infrastructure.InMemory;
using PolicyCopilot.Infrastructure.SemanticKernel;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options => options.OperationFilter<RequestExamplesOperationFilter>());
builder.Services.AddHealthChecks();
builder.Services.AddPolicyCopilotLocalMvp(builder.Configuration);
var c191LiveProviderEnabled = builder.Configuration.GetValue<bool>(
    "Hcp:ExperimentalEvidenceSelection:LiveProviderEnabled");
C191LiveEvidenceSelectionHostOptions? c191LiveHostOptions = null;
if (c191LiveProviderEnabled)
{
    c191LiveHostOptions = C191LiveEvidenceSelectionConfiguration.Load(builder.Configuration,
        builder.Environment, builder.Environment.ContentRootPath);
    builder.WebHost.UseUrls(c191LiveHostOptions.ApiListenAddress.AbsoluteUri);
    builder.Services.AddC191LiveOllamaEvidenceSelection(c191LiveHostOptions);
}

var app = builder.Build();
if (c191LiveHostOptions is not null)
    _ = app.Services.GetRequiredService<IOllamaGenerationRequestLedger>();
var configuredLanguageModelProvider = builder.Configuration[$"{LanguageModelProviderOptions.SectionName}:Provider"] ?? "Deterministic";
var evaluationOverrides = builder.Services.Where(descriptor =>
    descriptor.ServiceType == typeof(IPolicySearchService) ||
    (descriptor.ServiceType == typeof(ILanguageModelService) &&
     !ServiceCollectionExtensions.IsConfiguredLanguageModelProviderRegistration(descriptor) &&
     descriptor.ImplementationType != typeof(DeterministicGroundedLanguageModelService) &&
     descriptor.ImplementationType != typeof(SemanticKernelGroundedLanguageModelService))).ToArray();
var evaluation = new LocalEvaluation(app.Environment.ContentRootPath, app.Configuration, evaluationOverrides,
    configuredLanguageModelProvider);
var applicationStartedAt = DateTimeOffset.UtcNow;
app.UseExceptionHandler(error => error.Run(async context =>
{
    var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    context.Response.StatusCode = exception switch
    {
        ValidationException or ArgumentException or BadHttpRequestException or DomainRuleViolationException => StatusCodes.Status400BadRequest,
        SemanticKernelInferenceUnavailableException or SemanticKernelRequestTimeoutException => StatusCodes.Status503ServiceUnavailable,
        SemanticKernelContextLimitException => StatusCodes.Status413PayloadTooLarge,
        KeyNotFoundException => StatusCodes.Status404NotFound,
        _ => StatusCodes.Status500InternalServerError
    };
    var title = context.Response.StatusCode switch
    {
        StatusCodes.Status500InternalServerError => "An unexpected error occurred.",
        StatusCodes.Status503ServiceUnavailable => "Experimental language-model provider is unavailable.",
        _ => exception?.Message
    };
    await context.Response.WriteAsJsonAsync(new ProblemDetails
    {
        Status = context.Response.StatusCode,
        Title = title
    });
}));
if (app.Environment.IsDevelopment()) { app.UseSwagger(); app.UseSwaggerUI(); }

app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
app.MapGet("/api/health", () => Results.Ok(new { status = "ok" })).WithSummary("Check API health");

app.MapPost("/api/documents", async ([FromForm] DocumentUploadRequest request, HttpContext context,
    IHostEnvironment environment, IConfiguration configuration, LocalRagOptions ragOptions,
    IEvidenceSelectionExecutionPlan executionPlan, DocumentIngestionService service, CancellationToken ct) =>
{
    if (request.SyntheticForDevelopment && !environment.IsDevelopment())
        return Results.Problem(statusCode: StatusCodes.Status403Forbidden,
            title: "Synthetic development classification is only accepted in the Development environment.");
    if (request.SyntheticForDevelopment && configuration.GetValue<bool>("Hcp:ExperimentalEvidenceSelection:Enabled"))
    {
        if (request.File.Length > ragOptions.MaximumFileSizeBytes)
            return Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge,
                title: "The synthetic document exceeds the configured ingestion limit.");
        await using var verificationStream = request.File.OpenReadStream();
        var contentSha256 = Convert.ToHexString(await SHA256.HashDataAsync(verificationStream, ct)).ToLowerInvariant();
        if (!executionPlan.IsApprovedSyntheticDocument(request.Title, request.Jurisdiction,
                request.PlanType, request.EffectiveDate, request.ExpirationDate, contentSha256))
        {
            if (executionPlan is IC191SyntheticDocumentAuthorizationDiagnostics diagnostics)
            {
                var failedPredicates = diagnostics.GetSyntheticDocumentAuthorizationFailurePredicates(
                    request.Title, request.Jurisdiction, request.PlanType, request.EffectiveDate,
                    request.ExpirationDate, contentSha256);
                app.Logger.LogWarning(
                    "C191 synthetic document intake rejected by corpus authorization. Failed predicates: {FailedPredicates}",
                    string.Join(",", failedPredicates));
            }
            return Results.Problem(statusCode: StatusCodes.Status403Forbidden,
                title: "The synthetic document is not part of the owner-approved experimental corpus.");
        }
    }
    var correlationId = context.Request.Headers["X-Correlation-ID"].FirstOrDefault() ?? Guid.NewGuid().ToString("N");
    await using var stream = request.File.OpenReadStream();
    var result = await service.IngestAsync(new DocumentIngestionRequest(request.File.FileName, request.File.ContentType,
        request.Title, request.Jurisdiction, request.PlanType, request.EffectiveDate, request.ExpirationDate,
        stream, request.File.Length, "document-uploader", correlationId, request.SyntheticForDevelopment), ct);
    return Results.Created($"/api/documents/{result.DocumentId}", result);
}).DisableAntiforgery().Accepts<DocumentUploadRequest>("multipart/form-data").Produces<DocumentIngestionResult>(201)
  .ProducesProblem(400).WithSummary("Upload and index a plain-text policy")
  .WithDescription("Accepts a synthetic .txt healthcare policy, normalizes and chunks it, then stores it in memory.");

app.MapGet("/api/documents", async (IPolicyDocumentRepository repository, IPolicyChunkRepository chunks, CancellationToken ct) =>
{
    var allChunks = await chunks.ListAsync(ct);
    return Results.Ok((await repository.ListAsync(ct)).Select(x => new
    {
        x.Id,
        x.FileName,
        x.Title,
        x.Jurisdiction,
        x.PlanType,
        x.IsSyntheticData,
        status = x.Status.ToString(),
        chunkCount = allChunks.Count(c => c.PolicyDocumentId == x.Id),
        x.EffectiveDate,
        x.ExpirationDate,
        x.UploadedAt
    }));
}).WithSummary("List indexed policy documents");

app.MapGet("/api/documents/{id:guid}", async (Guid id, IPolicyDocumentRepository documents,
    IPolicyChunkRepository chunks, IAuditService audit, CancellationToken ct) =>
{
    var document = await documents.GetByIdAsync(id, ct);
    if (document is null) return Results.NotFound();
    var documentChunks = await chunks.ListByDocumentIdAsync(id, ct);
    var events = (await audit.ListAsync(ct)).Where(x => x.EntityId == id.ToString()).OrderBy(x => x.OccurredAt);
    return Results.Ok(new { document, chunkCount = documentChunks.Count, chunks = documentChunks, auditEvents = events });
}).WithSummary("Get an indexed policy document with chunks and ingestion audit events");

app.MapPost("/api/questions", async (AskQuestionRequest request, HttpContext httpContext, IHostEnvironment environment,
    IConfiguration configuration, PolicyQuestionService service, EvidenceSelectionQuestionService evidenceSelectionService,
    IEvidenceSelectionExecutionPlan executionPlan, IServer server, CancellationToken ct) =>
{
    if (request.UseExperimentalEvidenceSelection)
    {
        if (!environment.IsDevelopment() ||
            !C191LiveEvidenceSelectionConfiguration.IsRemoteAddressAllowed(
                httpContext.Connection.RemoteIpAddress, c191LiveHostOptions is not null) ||
            !configuration.GetValue<bool>("Hcp:ExperimentalEvidenceSelection:Enabled"))
            return Results.Problem(statusCode: StatusCodes.Status404NotFound,
                title: "The experimental evidence-selection path is only available from an enabled local Development host.");
        if (!request.AuthorizeExperimentalExecution)
            return Results.Problem(statusCode: StatusCodes.Status403Forbidden,
                title: "Explicit per-request experimental execution authorization is required.");

        if (c191LiveHostOptions is not null && !IsOnlyConfiguredLoopbackAddress(server,
                c191LiveHostOptions.ApiListenAddress))
            return Results.Problem(statusCode: StatusCodes.Status404NotFound,
                title: "The live experimental provider is not available on the configured literal loopback listener.");

        var applicationRequest = new EvaluatePolicyQuestionRequest(request.Question, request.UserId,
            request.CorrelationId, request.Jurisdiction, request.PlanType)
        {
            MemberConditions = request.MemberConditions,
            ExperimentalExecutionCaseId = request.ExperimentalExecutionCaseId
        };
        var authorization = executionPlan.Authorize(request.AuthorizeExperimentalExecution, applicationRequest);
        if (!authorization.Authorized)
            return Results.Problem(statusCode: StatusCodes.Status403Forbidden,
                title: "The request is not covered by the owner-approved execution plan.");
        var experimentalResult = await evidenceSelectionService.EvaluateAsync(
            applicationRequest,
            request.AuthorizeExperimentalExecution, ct);
        return Results.Ok(QuestionResponse.From(experimentalResult));
    }

    var result = await service.EvaluateAsync(new EvaluatePolicyQuestionRequest(request.Question, request.UserId,
        request.CorrelationId, request.Jurisdiction, request.PlanType), ct);
    return Results.Ok(QuestionResponse.From(result));
}).Produces<QuestionResponse>().ProducesProblem(400).WithSummary("Ask a grounded policy question")
  .WithDescription("Retrieves local policy chunks and returns a deterministic cited answer or an evidence refusal.");

app.MapGet("/api/questions/{id:guid}", async (Guid id, IQuestionResultRepository repository, CancellationToken ct) =>
{ var result = await repository.GetByQuestionIdAsync(id, ct); return result is null ? Results.NotFound() : Results.Ok(new { question = result.Question, response = QuestionResponse.From(result), recommendation = result.Recommendation }); })
    .WithSummary("Get a prior question result");
app.MapGet("/api/reviews", async (IHumanReviewService service, CancellationToken ct) => Results.Ok(await service.ListAsync(ct)))
    .WithSummary("List human reviews");
app.MapGet("/api/reviews/{id:guid}", async (Guid id, IHumanReviewService service, CancellationToken ct) =>
{ var review = await service.GetByIdAsync(id, ct); return review is null ? Results.NotFound() : Results.Ok(review); }).WithSummary("Get a human review");
app.MapPost("/api/reviews/{id:guid}/approve", async (Guid id, ReviewDecisionRequest request, IHumanReviewService service, CancellationToken ct) =>
    Results.Ok(await service.ApproveAsync(id, request.ReviewerId, request.ReviewerRole, request.Comments, request.CorrelationId, ct)))
    .ProducesProblem(400).WithSummary("Approve a pending recommendation").WithDescription("Requires a Reviewer or Administrator identity; a decided review is immutable.");
app.MapPost("/api/reviews/{id:guid}/reject", async (Guid id, ReviewDecisionRequest request, IHumanReviewService service, CancellationToken ct) =>
    Results.Ok(await service.RejectAsync(id, request.ReviewerId, request.ReviewerRole, request.Comments, request.CorrelationId, ct)))
    .ProducesProblem(400).WithSummary("Reject a pending recommendation").WithDescription("Requires a Reviewer or Administrator identity; a decided review is immutable.");

app.MapGet("/api/dashboard", async (IPolicyDocumentRepository documents, IPolicyChunkRepository chunks,
    IQuestionResultRepository questions, IHumanReviewService reviews, CancellationToken ct) =>
{
    var docs = await documents.ListAsync(ct); var allChunks = await chunks.ListAsync(ct);
    var results = await questions.ListAsync(ct); var allReviews = await reviews.ListAsync(ct);
    return Results.Ok(new
    {
        totalDocuments = docs.Count,
        totalChunks = allChunks.Count,
        totalQuestions = results.Count,
        pendingReviews = allReviews.Count(x => x.ReviewStatus == ReviewStatus.Pending),
        approvedReviews = allReviews.Count(x => x.ReviewStatus == ReviewStatus.Approved),
        rejectedReviews = allReviews.Count(x => x.ReviewStatus == ReviewStatus.Rejected),
        averageTotalLatency = results.Count == 0 ? 0 : results.Average(x => x.GroundedAnswer.TotalLatencyMilliseconds),
        estimatedTotalCost = results.Sum(x => x.GroundedAnswer.EstimatedCost),
        recentQuestions = results.Take(5).Select(x => new { x.Question.Id, x.Question.Question, x.Question.SubmittedAt, x.GroundedAnswer.SufficientEvidence }),
        recentDocuments = docs.OrderByDescending(x => x.UploadedAt).Take(5),
        pendingReviewItems = allReviews.Where(x => x.ReviewStatus == ReviewStatus.Pending).Take(5),
        providers = new
        {
            ai = new
            {
                configured = configuredLanguageModelProvider,
                lastExecution = results.OrderByDescending(result => result.Question.SubmittedAt)
                    .FirstOrDefault()?.GroundedAnswer.ProviderName ?? "NotExecuted",
                lastExecutionPath = results.OrderByDescending(result => result.Question.SubmittedAt)
                    .FirstOrDefault()?.EvidenceSelectionTrace is null ? "ConfiguredQuestionService" : "ExperimentalEvidenceSelection",
                experimentalEvidenceSelectionEnabled = app.Configuration.GetValue<bool>("Hcp:ExperimentalEvidenceSelection:Enabled"),
                lastEvidenceSelectionProvider = results.OrderByDescending(result => result.Question.SubmittedAt)
                    .FirstOrDefault()?.EvidenceSelectionTrace?.ExecutedProvider ?? "NotExecuted"
            },
            search = "in-memory-lexical", storage = "in-memory"
        }
    });
}).WithSummary("Get bounded dashboard summary data");

app.MapGet("/api/traces", async (IQuestionResultRepository questions, CancellationToken ct) =>
    Results.Ok((await questions.ListAsync(ct)).Select(ToTraceSummary))).WithSummary("List AI traces");
app.MapGet("/api/traces/{id:guid}", async (Guid id, IQuestionResultRepository questions, IAuditService audit,
    IHumanReviewService reviews, CancellationToken ct) =>
{
    var result = await questions.GetByQuestionIdAsync(id, ct); if (result is null) return Results.NotFound();
    var events = (await audit.ListAsync(ct)).Where(x => x.CorrelationId == result.Question.CorrelationId).OrderBy(x => x.OccurredAt);
    if (result.EvidenceSelectionTrace is { } selectionTrace)
    {
        var currentReview = selectionTrace.ReviewRecordId is { } reviewId
            ? await reviews.GetByIdAsync(reviewId, ct)
            : null;
        var pipeline = new List<string> { "QuestionSubmitted", "RetrievalCompleted" };
        pipeline.Add(selectionTrace.ExecutedProvider is null ? "SelectionProviderNotObserved" : "SelectionResponseObserved");
        pipeline.Add(selectionTrace.ValidationDisposition is null ? "IndependentValidationNotRun" : "IndependentValidationCompleted");
        pipeline.Add(selectionTrace.ReviewRecordCreated == true ? "ReviewRecordCreated" : "ReviewRecordNotCreated");
        pipeline.Add("ResponseReturned");
        return Results.Ok(new
        {
            summary = ToTraceSummary(result),
            request = new
            {
                result.Question.UserId,
                selectionTrace.Jurisdiction,
                selectionTrace.PlanType,
                selectionTrace.EvaluationDate,
                result.Question.CorrelationId,
                questionLength = result.Question.Question.Length,
                mode = "ExperimentalEvidenceSelection"
            },
            pipeline,
            retrieval = new
            {
                provider = selectionTrace.RetrievalProvider,
                resultCount = selectionTrace.RetrievalResults.Count,
                latencyMilliseconds = result.GroundedAnswer.RetrievalLatencyMilliseconds,
                results = selectionTrace.RetrievalResults.Select((item, index) => new
                {
                    rank = index + 1,
                    item.ChunkId,
                    item.PolicyDocumentId,
                    item.DocumentTitle,
                    item.Score,
                    item.Applicable,
                    item.ApplicabilityReason,
                    item.SyntheticData
                })
            },
            selection = new
            {
                configuredProvider = selectionTrace.ConfiguredProvider,
                executedProvider = selectionTrace.ExecutedProvider,
                modelName = selectionTrace.ModelName,
                observedModelIdentity = selectionTrace.ObservedModelIdentity,
                configuredModelIdentity = selectionTrace.ConfiguredModelIdentity,
                planObservedManifestDigest = selectionTrace.PlanObservedManifestDigest,
                cryptographicExecutionBinding = selectionTrace.CryptographicExecutionBinding,
                contractVersion = selectionTrace.ContractVersion,
                responseOrigin = selectionTrace.ResponseOrigin,
                originalSelectedEvidenceIds = selectionTrace.OriginalSelectedEvidenceIds,
                governingEvidenceIds = selectionTrace.GoverningEvidenceIds,
                supportingEvidenceIds = selectionTrace.SupportingEvidenceIds,
                providerReportedInputTokens = selectionTrace.ProviderReportedInputTokens,
                providerReportedOutputTokens = selectionTrace.ProviderReportedOutputTokens,
                providerElapsedMilliseconds = selectionTrace.ProviderElapsedMilliseconds,
                requestLedgerId = selectionTrace.ProviderRequestId,
                requestLedgerReceipt = selectionTrace.RequestLedgerReceipt
            },
            answer = new
            {
                origin = "ApplicationComposed",
                result.GroundedAnswer.Answer,
                result.GroundedAnswer.SufficientEvidence,
                citations = selectionTrace.ActualCitations
            },
            validation = new
            {
                disposition = selectionTrace.ValidationDisposition?.ToString() ?? "NotRun",
                findings = selectionTrace.ValidationFindings,
                applicabilityFindings = selectionTrace.ApplicabilityFindings,
                precedenceFindings = selectionTrace.PrecedenceFindings,
                selectionTrace.FailureOrAbstentionReason
            },
            review = new
            {
                status = currentReview?.ReviewStatus.ToString() ?? selectionTrace.ReviewStatus,
                pendingReviewStatus = currentReview?.ReviewStatus == ReviewStatus.Pending,
                recordCreated = selectionTrace.ReviewRecordCreated,
                recordId = selectionTrace.ReviewRecordId,
                currentRecordFound = currentReview is not null,
                finalReviewerDecision = currentReview?.ReviewStatus is ReviewStatus.Approved or ReviewStatus.Rejected
                    ? currentReview.ReviewStatus.ToString()
                    : null,
                reviewerId = currentReview?.ReviewerId,
                reviewerRole = currentReview?.ReviewerRole,
                reviewedAt = currentReview?.ReviewedAt,
                persistence = selectionTrace.ReviewRecordPersistence,
                recommendationReturned = result.Recommendation is not null
            },
            usage = new
            {
                result.GroundedAnswer.InputTokens,
                result.GroundedAnswer.OutputTokens,
                tokenUsageKind = result.GroundedAnswer.TokenUsageKind.ToString(),
                result.GroundedAnswer.EstimatedCost,
                result.GroundedAnswer.TotalLatencyMilliseconds
            },
            audit = events
        });
    }

    return Results.Ok(new
    {
        summary = ToTraceSummary(result),
        request = new { result.Question.UserId, jurisdiction = "Applied at request", planType = "Applied at request", result.Question.CorrelationId, questionLength = result.Question.Question.Length },
        pipeline = new[] { "Request received", "Validation completed", "Retrieval started", "Retrieval completed", "Context assembled", "Language-model call started", "Language-model call completed", "Answer validated", "Recommendation classified", result.Recommendation is null ? "Review not required" : "Review created", "Response returned" },
        retrieval = new
        {
            provider = "in-memory-lexical",
            resultCount = result.UsageTelemetry.RetrievedChunkCount,
            topK = 5,
            latencyMilliseconds = result.GroundedAnswer.RetrievalLatencyMilliseconds,
            results = result.GroundedAnswer.Citations.Select((x, i) => new { rank = i + 1, score = "deterministic lexical", matchedTerms = Array.Empty<string>(), x.ChunkId, x.DocumentTitle, x.Section, contentPreview = x.QuotedText })
        },
        model = new
        {
            configuredProvider = configuredLanguageModelProvider,
            provider = result.GroundedAnswer.ProviderName,
            name = result.GroundedAnswer.ModelName,
            result.GroundedAnswer.ModelVersion,
            result.GroundedAnswer.PromptVersion,
            result.GroundedAnswer.InputTokens,
            result.GroundedAnswer.OutputTokens,
            tokenUsageKind = result.GroundedAnswer.TokenUsageKind.ToString(),
            latencyMilliseconds = result.GroundedAnswer.ModelLatencyMilliseconds
        },
        validation = new { result.GroundedAnswer.SufficientEvidence, citationValidation = true, invalidCitationsRejected = true, recommendationIntentDetected = result.Recommendation is not null, result.GroundedAnswer.MissingInformation },
        usage = new
        {
            result.GroundedAnswer.InputTokens,
            result.GroundedAnswer.OutputTokens,
            tokenUsageKind = result.GroundedAnswer.TokenUsageKind.ToString(),
            result.GroundedAnswer.EstimatedCost,
            result.GroundedAnswer.TotalLatencyMilliseconds
        },
        audit = events
    });
}).WithSummary("Get a safe AI trace");

app.MapGet("/api/evaluations", async (string? version, CancellationToken ct) => Results.Ok(await evaluation.ListAsync(ct, version)))
    .WithSummary("List local evaluation cases");
app.MapPost("/api/evaluations/run", async (string? version, CancellationToken ct) => Results.Ok(await evaluation.RunAllAsync(ct, version)))
    .WithSummary("Run all deterministic evaluations");
app.MapPost("/api/evaluations/{id}/run", async Task<IResult> (string id, string? version, CancellationToken ct) =>
{
    var result = await evaluation.RunOneAsync(id, ct, version);
    return result is null ? Results.NotFound() : Results.Ok(result);
}).WithSummary("Run one deterministic evaluation");

app.MapGet("/api/system/status", async (IHostEnvironment environment, IPolicyDocumentRepository documents,
    IQuestionResultRepository questions, IHumanReviewService reviews, CancellationToken ct) =>
{
    var reviewItems = await reviews.ListAsync(ct);
    var questionResults = await questions.ListAsync(ct);
    var lastExecutionProvider = questionResults.OrderByDescending(result => result.Question.SubmittedAt)
        .FirstOrDefault()?.GroundedAnswer.ProviderName ?? "NotExecuted";
    return Results.Ok(new
    {
        version = typeof(Program).Assembly.GetName().Version?.ToString() ?? "1.0.0",
        environment = environment.EnvironmentName,
        apiHealth = "Healthy",
        aiProvider = lastExecutionProvider,
        configuredAiProvider = configuredLanguageModelProvider,
        lastExecutionAiProvider = lastExecutionProvider,
        searchProvider = "in-memory-lexical",
        storageProvider = "in-memory",
        messagingProvider = "in-memory",
        eventProvider = "in-memory",
        traceProvider = "in-memory-audit-and-trace",
        applicationStartedAt,
        currentUtcTime = DateTimeOffset.UtcNow,
        documentCount = (await documents.ListAsync(ct)).Count,
        questionCount = questionResults.Count,
        pendingReviewCount = reviewItems.Count(x => x.ReviewStatus == ReviewStatus.Pending)
    });
}).WithSummary("Get safe local provider and application status");

app.Run();

static object ToTraceSummary(EvaluatePolicyQuestionResult x) => new
{
    questionId = x.Question.Id,
    question = x.Question.Question,
    x.Question.CorrelationId,
    timestamp = x.Question.SubmittedAt,
    x.GroundedAnswer.SufficientEvidence,
    answerOrigin = x.EvidenceSelectionTrace is null ? "ConfiguredQuestionService" : "ApplicationComposed",
    executionPath = x.EvidenceSelectionTrace is null ? "ConfiguredQuestionService" : "ExperimentalEvidenceSelection",
    retrievalResultCount = x.UsageTelemetry.RetrievedChunkCount,
    provider = x.GroundedAnswer.ProviderName,
    configuredSelectionProvider = x.EvidenceSelectionTrace?.ConfiguredProvider,
    executedSelectionProvider = x.EvidenceSelectionTrace?.ExecutedProvider,
    requestLedgerReceipt = x.EvidenceSelectionTrace?.RequestLedgerReceipt,
    selectionValidationDisposition = x.EvidenceSelectionTrace?.ValidationDisposition?.ToString(),
    model = x.GroundedAnswer.ModelName,
    totalLatency = x.GroundedAnswer.TotalLatencyMilliseconds,
    estimatedCost = x.GroundedAnswer.EstimatedCost,
    tokenUsageKind = x.GroundedAnswer.TokenUsageKind.ToString(),
    reviewStatus = x.Recommendation?.ReviewStatus.ToString() ?? "NotRequired"
};

static bool IsOnlyConfiguredLoopbackAddress(IServer server, Uri configuredAddress)
{
    var addresses = server.Features.Get<IServerAddressesFeature>()?.Addresses;
    return addresses is { Count: 1 } && Uri.TryCreate(addresses.Single(), UriKind.Absolute, out var actual) &&
           actual.Scheme == Uri.UriSchemeHttp &&
           System.Net.IPAddress.TryParse(actual.Host, out var ip) && System.Net.IPAddress.IsLoopback(ip) &&
           string.Equals(actual.GetLeftPart(UriPartial.Authority) + "/", configuredAddress.AbsoluteUri,
               StringComparison.OrdinalIgnoreCase);
}

public partial class Program;

internal sealed class LocalEvaluation(string contentRoot, IConfiguration configuration, ServiceDescriptor[] overrides,
    string configuredLanguageModelProvider)
{
    private const string DatasetPath = "evals/dataset.jsonl";
    private const string ExpectationsPath = "evals/expected-results.json";
    private const string LabelsPath = "evals/relevance-labels.json";
    private const string V2DirectoryPath = "evals/v2";
    private const string Actor = "synthetic-evaluation";
    private const string CostDescription = "Estimated inference cost from the local token and rate calculator.";
    private const string InvalidCitationRejection = "The model returned a citation that was not present in the retrieval results.";
    private const string MissingCitationRejection = "A sufficient-evidence answer must contain at least one valid citation.";
    private static readonly string[] SamplePaths =
    [
        "samples/mri-medical-necessity-policy.txt",
        "samples/physical-therapy-coverage-policy.txt",
        "samples/specialty-medication-policy.txt"
    ];
    private static readonly IReadOnlyDictionary<string, string> V2DocumentPaths = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["mri-medical-necessity"] = "policies/mri-medical-necessity-policy.txt",
        ["physical-therapy-coverage"] = "policies/physical-therapy-coverage-policy.txt",
        ["specialty-medication"] = "policies/specialty-medication-policy.txt",
        ["emergency-admission-base"] = "policies/emergency-admission-base-policy.txt",
        ["emergency-admission-rider"] = "policies/emergency-admission-notice-rider.txt",
        ["inpatient-rehab-criteria"] = "policies/inpatient-rehabilitation-criteria-policy.txt",
        ["inpatient-rehab-exceptions"] = "policies/inpatient-rehabilitation-exceptions-policy.txt",
        ["day-surgery-policy-a"] = "policies/day-surgery-policy-a.txt",
        ["day-surgery-policy-b"] = "policies/day-surgery-policy-b.txt",
        ["home-infusion-policy-a"] = "policies/home-infusion-policy-a.txt",
        ["home-infusion-policy-b"] = "policies/home-infusion-policy-b.txt",
        ["oncology-precertification-2022"] = "policies/oncology-precertification-2022.txt",
        ["retired-imaging-waiver-2022"] = "policies/retired-imaging-waiver-2022.txt"
    };
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<object> ListAsync(CancellationToken ct, string? version = null)
    {
        var catalog = await LoadAsync(ct, version);
        if (catalog.Version == "v2")
        {
            return new
            {
                version = catalog.Version,
                catalog.EvaluationClock,
                providers = new { configured = configuredLanguageModelProvider, evaluationExecution = "Deterministic" },
                fixtureInventory = catalog.Documents!.Select(document => new
                {
                    document.Manifest.DocumentId,
                    document.Manifest.Title,
                    document.Manifest.RelativePath,
                    document.Manifest.Sha256,
                    document.Manifest.Jurisdiction,
                    document.Manifest.PlanType,
                    document.Manifest.EffectiveDate,
                    document.Manifest.ExpirationDate
                }).ToArray(),
                acceptanceContract = catalog.Contract,
                cases = catalog.Cases.Select(item => new
                {
                    item.Input.Id,
                    item.Input.Question,
                    item.Input.Category,
                    item.Input.Jurisdiction,
                    item.Input.PlanType,
                    expectedBehavior = item.Expectation,
                    scored = item.Label.Scorable,
                    reason = item.Label.Reason,
                    expectedCitations = item.Label.RequiredCitationDocumentTitles ?? [],
                    expectedSufficientEvidence = item.Label.Answerable,
                    item.Label.ExpectedPolicyPrecedence,
                    item.Label.ConflictExpected,
                    item.Label.HumanReviewRequired
                }).ToArray(),
                caseCount = catalog.Cases.Length,
                scorableCaseCount = catalog.Cases.Count(item => item.Label.Scorable)
            };
        }

        return new
        {
            catalog.EvaluationClock,
            providers = new { configured = configuredLanguageModelProvider, evaluationExecution = "Deterministic" },
            cases = catalog.Cases.Select(item => new
            {
                item.Input.Id,
                item.Input.Question,
                item.Input.Category,
                item.Input.Jurisdiction,
                item.Input.PlanType,
                expectedBehavior = item.Expectation,
                scored = item.Label.Scorable,
                reason = item.Label.Reason,
                expectedCitations = item.Label.RequiredCitationDocumentTitles ?? [],
                expectedSufficientEvidence = item.Label.Answerable
            }).ToArray(),
            summary = Summarize(catalog.Cases, [])
        };
    }

    public async Task<object> RunAllAsync(CancellationToken ct, string? version = null)
    {
        var catalog = await LoadAsync(ct, version);
        var rows = await RunAsync(catalog, catalog.Cases, ct);
        if (catalog.Version == "v2")
        {
            return new
            {
                version = catalog.Version,
                catalog.EvaluationClock,
                providers = new { configured = configuredLanguageModelProvider, evaluationExecution = "Deterministic" },
                fixtureInventory = catalog.Documents!.Select(document => new
                {
                    document.Manifest.DocumentId,
                    document.Manifest.Title,
                    document.Manifest.Sha256,
                    document.Manifest.Jurisdiction,
                    document.Manifest.PlanType,
                    document.Manifest.EffectiveDate,
                    document.Manifest.ExpirationDate
                }).ToArray(),
                results = rows,
                summary = SummarizeV2(catalog.Cases, rows)
            };
        }
        return new
        {
            catalog.EvaluationClock,
            providers = new { configured = configuredLanguageModelProvider, evaluationExecution = "Deterministic" },
            results = rows,
            summary = Summarize(catalog.Cases, rows)
        };
    }

    public async Task<EvaluationRow?> RunOneAsync(string id, CancellationToken ct, string? version = null)
    {
        var catalog = await LoadAsync(ct, version);
        var item = catalog.Cases.SingleOrDefault(item => item.Input.Id == id);
        return item is null ? null : (await RunAsync(catalog, [item], ct))[0];
    }

    private async Task<Catalog> LoadAsync(CancellationToken ct, string? version)
    {
        var root = FindRoot();
        var selectedVersion = NormalizeVersion(version);
        if (selectedVersion == "v2")
            return await LoadV2Async(root, ct);

        var lines = await File.ReadAllLinesAsync(Path.Combine(root, DatasetPath), ct);
        var inputs = lines.Where(line => !string.IsNullOrWhiteSpace(line)).Select(Parse<CaseInput>).ToArray();
        var expectations = Parse<ExpectationFile>(await File.ReadAllTextAsync(Path.Combine(root, ExpectationsPath), ct));
        var labels = Parse<LabelFile>(await File.ReadAllTextAsync(Path.Combine(root, LabelsPath), ct));
        var inputIds = inputs.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var expectationById = expectations.ExpectedBehavior.ToDictionary(item => item.GetProperty("id").GetString()!, StringComparer.Ordinal);
        var labelById = labels.CaseLabels.ToDictionary(item => item.Id, StringComparer.Ordinal);
        if (inputIds.Contains(string.Empty) || inputIds.Contains(null!) || inputIds.Count != inputs.Length ||
            !inputIds.SetEquals(expectationById.Keys) || !inputIds.SetEquals(labelById.Keys))
            throw new InvalidOperationException("The evaluation case inventories must contain the same unique IDs.");
        if (!labels.FixtureSeed!.SamplePaths.SequenceEqual(SamplePaths, StringComparer.Ordinal))
            throw new InvalidOperationException("The evaluation catalog must use the pinned sample policies.");

        var cases = inputs.Select(item => new EvaluationCase(item, expectationById[item.Id], labelById[item.Id])).ToArray();
        return new Catalog(root, labels.EvaluationClock, labels.FixtureSeed, cases, "v1");
    }

    private async Task<Catalog> LoadV2Async(string root, CancellationToken ct)
    {
        var fixtureRoot = Path.Combine(root, V2DirectoryPath);
        var manifest = Parse<V2Manifest>(await File.ReadAllTextAsync(Path.Combine(fixtureRoot, "manifest.json"), ct));
        if (manifest.Schema != "healthcare-policy-copilot-fixture-inventory.v2" || manifest.Version != "v2" ||
            manifest.Documents is null || manifest.Documents.Length != V2DocumentPaths.Count ||
            manifest.Documents.Select(document => document.DocumentId).Distinct(StringComparer.Ordinal).Count() != manifest.Documents.Length ||
            manifest.Documents.Select(document => document.RelativePath).Distinct(StringComparer.OrdinalIgnoreCase).Count() != manifest.Documents.Length)
            throw new InvalidOperationException("The V2 fixture inventory is malformed or has an unexpected document count.");

        var evaluationClock = DateTimeOffset.ParseExact(manifest.EvaluationClock, "yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        if (manifest.Documents.Any(document => !V2DocumentPaths.TryGetValue(document.DocumentId, out var expectedPath) ||
                !string.Equals(document.RelativePath, expectedPath, StringComparison.Ordinal)))
            throw new InvalidOperationException("The V2 inventory may reference only the registered policy fixture paths.");

        var documents = new List<VersionedDocument>(manifest.Documents.Length);
        foreach (var document in manifest.Documents)
        {
            var effectiveDate = ParseFixtureDate(document.EffectiveDate, "effectiveDate");
            DateOnly? expirationDate = document.ExpirationDate is null ? null : ParseFixtureDate(document.ExpirationDate, "expirationDate");
            if (string.IsNullOrWhiteSpace(document.Title) || string.IsNullOrWhiteSpace(document.Jurisdiction) ||
                string.IsNullOrWhiteSpace(document.PlanType) || expirationDate is { } expiration && expiration < effectiveDate ||
                !Regex.IsMatch(document.Sha256, "^[0-9a-f]{64}$", RegexOptions.CultureInvariant))
                throw new InvalidOperationException($"The V2 metadata for document '{document.DocumentId}' is invalid.");

            var path = ResolveFixturePath(fixtureRoot, document.RelativePath);
            var bytes = await File.ReadAllBytesAsync(path, ct);
            if (bytes.Length == 0 || bytes.Length > 2_097_152 ||
                !string.Equals(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), document.Sha256, StringComparison.Ordinal))
                throw new InvalidOperationException($"The V2 policy hash or size is invalid for document '{document.DocumentId}'.");

            string content;
            try
            {
                content = new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException exception)
            {
                throw new InvalidOperationException($"The V2 policy '{document.DocumentId}' is not valid UTF-8.", exception);
            }
            ValidateDocumentHeader(document, content, effectiveDate, expirationDate);
            documents.Add(new VersionedDocument(document, effectiveDate, expirationDate, content));
        }

        var v2DatasetPath = Path.Combine(fixtureRoot, "dataset.jsonl");
        var inputs = (await File.ReadAllLinesAsync(v2DatasetPath, ct)).Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(Parse<CaseInput>).ToArray();
        var v1Inputs = (await File.ReadAllLinesAsync(Path.Combine(root, DatasetPath), ct)).Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(Parse<CaseInput>).ToArray();
        if (!inputs.SequenceEqual(v1Inputs) || inputs.Length != 10)
            throw new InvalidOperationException("V2 must preserve all ten V1 case IDs, question texts, and request metadata.");

        var expectations = Parse<ExpectationFile>(await File.ReadAllTextAsync(Path.Combine(fixtureRoot, "expected-results.json"), ct));
        var labels = Parse<LabelFile>(await File.ReadAllTextAsync(Path.Combine(fixtureRoot, "labels.json"), ct));
        var contract = Parse<V2AcceptanceContract>(await File.ReadAllTextAsync(Path.Combine(fixtureRoot, "acceptance-contract.json"), ct));
        var inputIds = inputs.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var expectationById = expectations.ExpectedBehavior.ToDictionary(item => item.GetProperty("id").GetString()!, StringComparer.Ordinal);
        var labelById = labels.CaseLabels.ToDictionary(item => item.Id, StringComparer.Ordinal);
        if (labels.Schema != "healthcare-policy-copilot-independent-evaluation-labels.v2" ||
            !string.Equals(labels.EvaluationClock, manifest.EvaluationClock, StringComparison.Ordinal) ||
            !inputIds.SetEquals(expectationById.Keys) || !inputIds.SetEquals(labelById.Keys) ||
            labels.CaseLabels.Any(label => !label.Scorable || label.ExpectedNoAnswer is null ||
                label.ExpectedPolicyPrecedence is null || label.ConflictExpected is null || label.HumanReviewRequired is null ||
                label.ProhibitedConclusions is null))
            throw new InvalidOperationException("The V2 labels, expectations, and inventory must align and define every scorable policy behavior.");
        if (contract.Schema != "healthcare-policy-copilot-evaluation-acceptance.v2" ||
            contract.AcceptanceCriteria.Length < 8 || contract.NegativeControls.Length < 4 ||
            labels.MetricContract is null || labels.MetricContract.Count < 10 ||
            !contract.MetricContract.OrderBy(item => item.Key, StringComparer.Ordinal)
                .SequenceEqual(labels.MetricContract.OrderBy(item => item.Key, StringComparer.Ordinal)))
            throw new InvalidOperationException("The V2 acceptance contract is incomplete or has an unexpected schema.");

        var documentById = documents.ToDictionary(document => document.Manifest.DocumentId, StringComparer.Ordinal);
        foreach (var label in labels.CaseLabels)
        {
            var citationIds = label.RequiredCitationDocumentIds ?? [];
            var citationTitles = label.RequiredCitationDocumentTitles ?? [];
            if (citationIds.Length != citationIds.Distinct(StringComparer.Ordinal).Count() ||
                citationIds.Length != citationTitles.Length ||
                citationIds.Any(id => !documentById.ContainsKey(id)) ||
                !citationIds.Select(id => documentById[id].Manifest.Title).ToHashSet(StringComparer.Ordinal).SetEquals(citationTitles))
                throw new InvalidOperationException($"The V2 citation labels are inconsistent for case '{label.Id}'.");

            foreach (var evidence in label.RelevantEvidence)
            {
                if (evidence.DocumentId is null || !documentById.TryGetValue(evidence.DocumentId, out var source) ||
                    !string.Equals(source.Manifest.Title, evidence.DocumentTitle, StringComparison.Ordinal) ||
                    !ContainsNormalized(source.Content, evidence.RequiredPassage))
                    throw new InvalidOperationException($"The V2 evidence label for case '{label.Id}' does not match its hashed source document.");
            }
        }

        var cases = inputs.Select(item => new EvaluationCase(item, expectationById[item.Id], labelById[item.Id])).ToArray();
        return new Catalog(root, manifest.EvaluationClock, null, cases, "v2", documents.ToArray(), contract);
    }

    private static string NormalizeVersion(string? version) => version?.Trim().ToLowerInvariant() switch
    {
        null or "" or "v1" => "v1",
        "v2" => "v2",
        _ => throw new ArgumentException("The evaluation version must be 'v1' or 'v2'.")
    };

    private static DateOnly ParseFixtureDate(string value, string field) => DateOnly.TryParseExact(value, "yyyy-MM-dd",
        CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
        ? date : throw new InvalidOperationException($"The V2 fixture {field} must use YYYY-MM-DD.");

    private static string ResolveFixturePath(string fixtureRoot, string relativePath)
    {
        if (Path.IsPathRooted(relativePath) || !relativePath.StartsWith("policies/", StringComparison.Ordinal) ||
            relativePath.Split(['/', '\\'], StringSplitOptions.None).Any(part => part is "" or "." or ".."))
            throw new InvalidOperationException("V2 fixture paths must be registered relative policy paths without traversal segments.");

        var path = Path.GetFullPath(Path.Combine(fixtureRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        var expectedPrefix = Path.GetFullPath(Path.Combine(fixtureRoot, "policies")) + Path.DirectorySeparatorChar;
        if (!path.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("A V2 fixture path escaped its registered policy root.");

        for (var current = new FileInfo(path); current is not null; current = current.Directory is null ? null : new FileInfo(current.Directory.FullName))
        {
            if ((File.GetAttributes(current.FullName) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("V2 policy fixtures cannot be loaded through a reparse point.");
            if (string.Equals(current.FullName, Path.GetFullPath(fixtureRoot), StringComparison.OrdinalIgnoreCase))
                break;
        }
        return path;
    }

    private static void ValidateDocumentHeader(FixtureDocument document, string content, DateOnly effectiveDate, DateOnly? expirationDate)
    {
        var lines = content.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var expectedExpiration = expirationDate is null ? null : $"Expiration Date: {expirationDate.Value.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)}";
        if (lines.Length < 4 || !string.Equals(lines[0], document.Title, StringComparison.Ordinal) ||
            !lines.Contains($"Jurisdiction: {document.Jurisdiction}", StringComparer.Ordinal) ||
            !lines.Contains($"Plan Type: {document.PlanType}", StringComparer.Ordinal) ||
            !lines.Contains($"Effective Date: {effectiveDate.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)}", StringComparer.Ordinal) ||
            (expectedExpiration is not null && !lines.Contains(expectedExpiration, StringComparer.Ordinal)) ||
            (expectedExpiration is null && lines.Any(line => line.StartsWith("Expiration Date:", StringComparison.Ordinal)))
        )
            throw new InvalidOperationException($"The V2 header does not match manifest metadata for document '{document.DocumentId}'.");
    }

    private string FindRoot()
    {
        for (var directory = new DirectoryInfo(contentRoot); directory is not null; directory = directory.Parent)
        {
            var root = directory.FullName;
            if (File.Exists(Path.Combine(root, DatasetPath)) &&
                File.Exists(Path.Combine(root, ExpectationsPath)) &&
                File.Exists(Path.Combine(root, LabelsPath)) &&
                SamplePaths.All(path => File.Exists(Path.Combine(root, path))))
                return root;
        }
        throw new InvalidOperationException("The pinned evaluation fixture files could not be located from the application content root.");
    }

    private static T Parse<T>(string json) where T : class => JsonSerializer.Deserialize<T>(json, JsonOptions)
        ?? throw new InvalidOperationException("An evaluation fixture contained null instead of the required data.");

    private async Task<EvaluationRow[]> RunAsync(Catalog catalog, EvaluationCase[] cases, CancellationToken ct)
    {
        var clock = DateTimeOffset.ParseExact(catalog.EvaluationClock, "yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        await using var provider = CreateProvider(clock);
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await SeedAsync(catalog, services.GetRequiredService<DocumentIngestionService>(), ct);
        var allChunks = await services.GetRequiredService<IPolicyChunkRepository>().ListAsync(ct);
        var minimumRelevanceScore = services.GetRequiredService<LocalRagOptions>().MinimumRelevanceScore;

        var questions = services.GetRequiredService<PolicyQuestionService>();
        var search = services.GetRequiredService<RecordedSearch>();
        var model = services.GetRequiredService<RecordedModel>();
        var costs = services.GetRequiredService<IUsageCostCalculator>();
        var rows = new List<EvaluationRow>(cases.Length);
        foreach (var item in cases)
        {
            ct.ThrowIfCancellationRequested();
            var input = item.Input;
            var request = new EvaluatePolicyQuestionRequest(input.Question, Actor, $"{Actor}-{input.Id}", input.Jurisdiction, input.PlanType);
            search.Reset();
            model.Reset();
            var started = Stopwatch.GetTimestamp();
            EvaluatePolicyQuestionResult result;
            try
            {
                result = await questions.EvaluateAsync(request, ct);
            }
            catch (InvalidOperationException exception) when (
                model.LastResponse is not null && IsExpectedPolicyResponseRejection(exception))
            {
                var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                var rejected = ScoreRejected(item, model.LastResponse, search.Retrieved, costs, exception, elapsed);
                var assessed = catalog.Version == "v2"
                    ? ApplyV2Assessment(item, rejected, allChunks, catalog.Documents!, minimumRelevanceScore)
                    : rejected;
                rows.Add(assessed with
                {
                    ConfiguredProvider = configuredLanguageModelProvider,
                    ExecutionProvider = model.LastResponse.ProviderName
                });
                continue;
            }

            var observedLatency = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            var modelResponse = model.LastResponse
                ?? throw new InvalidOperationException("The grounded-answer pipeline completed without recording its model response.");
            var scored = Score(item, result, search.Retrieved, observedLatency, modelResponse);
            var scoredAndAssessed = catalog.Version == "v2"
                ? ApplyV2Assessment(item, scored, allChunks, catalog.Documents!, minimumRelevanceScore)
                : scored;
            rows.Add(scoredAndAssessed with
            {
                ConfiguredProvider = configuredLanguageModelProvider,
                ExecutionProvider = modelResponse.ProviderName
            });
        }
        return rows.ToArray();
    }

    private static bool IsExpectedPolicyResponseRejection(InvalidOperationException exception) =>
        exception.Message is InvalidCitationRejection or MissingCitationRejection;

    private ServiceProvider CreateProvider(DateTimeOffset clock)
    {
        var services = new ServiceCollection();
        services.AddPolicyCopilotLocalMvp(configuration);
        services.RemoveAll<IClock>();
        services.AddSingleton<IClock>(new FixedClock(clock));
        services.RemoveAll<IPolicySearchService>();
        services.RemoveAll<ILanguageModelService>();

        var searchKey = new object();
        var modelKey = new object();
        services.AddKeyedSingleton<ILanguageModelService, DeterministicGroundedLanguageModelService>(modelKey);
        foreach (var descriptor in overrides.Where(item => !item.IsKeyedService))
        {
            if (descriptor.ServiceType == typeof(ILanguageModelService))
            {
                var keyedModel = descriptor.ImplementationType is { } modelImplementationType
                    ? ServiceDescriptor.DescribeKeyed(typeof(ILanguageModelService), modelKey, modelImplementationType, descriptor.Lifetime)
                    : descriptor.ImplementationFactory is { } modelFactory
                        ? ServiceDescriptor.DescribeKeyed(typeof(ILanguageModelService), modelKey, (sp, _) => modelFactory(sp), descriptor.Lifetime)
                        : ServiceDescriptor.KeyedSingleton(typeof(ILanguageModelService), modelKey, descriptor.ImplementationInstance!);
                ((IServiceCollection)services).Add(keyedModel);
                continue;
            }

            var keyed = descriptor.ImplementationType is { } implementationType
                ? ServiceDescriptor.DescribeKeyed(typeof(IPolicySearchService), searchKey, implementationType, descriptor.Lifetime)
                : descriptor.ImplementationFactory is { } factory
                    ? ServiceDescriptor.DescribeKeyed(typeof(IPolicySearchService), searchKey, (sp, _) => factory(sp), descriptor.Lifetime)
                    : ServiceDescriptor.KeyedSingleton(typeof(IPolicySearchService), searchKey, descriptor.ImplementationInstance!);
            ((IServiceCollection)services).Add(keyed);
        }
        services.AddScoped(sp => new RecordedModel(sp.GetRequiredKeyedService<ILanguageModelService>(modelKey)));
        services.AddScoped<ILanguageModelService>(sp => sp.GetRequiredService<RecordedModel>());
        services.AddScoped(sp => new RecordedSearch(sp.GetRequiredKeyedService<IPolicySearchService>(searchKey)));
        services.AddScoped<IPolicySearchService>(sp => sp.GetRequiredService<RecordedSearch>());
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private static async Task SeedAsync(Catalog catalog, DocumentIngestionService ingestion, CancellationToken ct)
    {
        if (catalog.Version == "v2")
        {
            foreach (var document in catalog.Documents!)
            {
                var bytes = Encoding.UTF8.GetBytes(document.Content);
                await using var stream = new MemoryStream(bytes, writable: false);
                await ingestion.IngestAsync(new DocumentIngestionRequest(Path.GetFileName(document.Manifest.RelativePath),
                    "text/plain", document.Manifest.Title, document.Manifest.Jurisdiction, document.Manifest.PlanType,
                    document.EffectiveDate, document.ExpirationDate, stream, bytes.Length, Actor,
                    $"{Actor}-v2-{document.Manifest.DocumentId}"), ct);
            }
            return;
        }

        var seed = catalog.Seed!;
        foreach (var path in seed.SamplePaths)
        {
            var text = await File.ReadAllTextAsync(Path.Combine(catalog.Root, path), ct);
            var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (lines[i] == "Jurisdiction: GA")
                    lines[i] = "Jurisdiction: US";
            }
            var bytes = Encoding.UTF8.GetBytes(string.Join('\n', lines));
            var fileName = Path.GetFileName(path);
            await using var stream = new MemoryStream(bytes, writable: false);
            await ingestion.IngestAsync(new DocumentIngestionRequest(fileName, "text/plain", lines[0],
                seed.Jurisdiction, seed.PlanType, seed.EffectiveDate, seed.ExpirationDate,
                stream, bytes.Length, Actor, $"{Actor}-{fileName}"), ct);
        }
    }

    private static EvaluationRow Score(EvaluationCase item, EvaluatePolicyQuestionResult result,
        IReadOnlyList<PolicySearchResult> retrieved, double elapsed, GroundedModelResponse modelResponse)
    {
        var label = item.Label;
        var answer = result.GroundedAnswer;
        var citationTitles = answer.Citations.Select(citation => citation.DocumentTitle).Distinct(StringComparer.Ordinal).ToArray();
        var citationDetails = answer.Citations.Select(citation => new EvaluationCitation(citation.DocumentTitle,
            citation.Section, citation.PageNumber, citation.ChunkId, citation.ChunkIndex, citation.QuotedText)).ToArray();
        var topFive = retrieved.Take(5).Select((hit, index) => new RetrievedChunk(index + 1, hit.Chunk.Id,
            hit.Chunk.DocumentTitle, hit.Chunk.Section, hit.Chunk.Content, hit.Score, hit.MatchedTerms)).ToArray();
        var metrics = new Dictionary<string, Metric>(StringComparer.Ordinal);
        var failures = new List<string>();
        var facts = label.RequiredAnswerFacts ?? [];
        var titles = label.RequiredCitationDocumentTitles ?? [];
        var relevance = label.RelevantEvidence;
        var reviewStatus = result.Recommendation?.ReviewStatus;
        var humanReviewRequired = result.UsageTelemetry.HumanReviewRequired;

        void Check(string name, bool applies, bool passed, string failure)
        {
            metrics.Add(name, applies ? new Metric(passed ? 1 : 0, 1) : new Metric(0, 0));
            if (applies && !passed)
                failures.Add(failure);
        }

        var answerable = label.Scorable && label.Answerable == true;
        Check("evidenceAccuracy", answerable && facts.Length > 0,
            answer.SufficientEvidence && facts.All(fact => ContainsNormalized(answer.Answer, fact)),
            "The grounded answer is insufficient or omits at least one required answer fact.");
        Check("citationCorrectness", answerable && titles.Length > 0,
            citationTitles.ToHashSet(StringComparer.Ordinal).SetEquals(titles),
            "The citation titles omit a required document or include an unexpected document.");

        var relevanceCount = label.Scorable ? relevance.Length : 0;
        var matchedPassages = relevanceCount == 0 ? 0 : relevance.Count(evidence => topFive.Any(chunk =>
            chunk.DocumentTitle == evidence.DocumentTitle && ContainsNormalized(chunk.Content, evidence.RequiredPassage)));
        Check("retrievalHit", relevanceCount > 0, matchedPassages > 0,
            "Retrieval found none of the labeled passages in the top five chunks.");
        metrics.Add("recallAt5", new Metric(matchedPassages, relevanceCount));
        if (matchedPassages < relevanceCount)
            failures.Add($"Top-five retrieval found {matchedPassages} of {relevanceCount} labeled passages.");

        Check("noAnswerAccuracy", label.Scorable && label.ExpectedNoAnswer == true,
            !answer.SufficientEvidence && answer.Citations.Count == 0,
            "The no-answer case requires insufficient evidence and zero citations.");
        if (label.Scorable && label.HumanReviewRequired == true &&
            (!humanReviewRequired || reviewStatus != ReviewStatus.Pending))
            failures.Add("The case requires an actual pending recommendation for human review.");

        bool? passed = label.Scorable ? failures.Count == 0 : null;
        metrics.Add("overallPassRate", new Metric(passed == true ? 1 : 0, label.Scorable ? 1 : 0));
        return new EvaluationRow(item.Input.Id, item.Input.Question, label.Scorable, label.Reason, passed,
            answer.Answer, citationTitles, answer.SufficientEvidence, topFive.Select(chunk => chunk.ChunkId).ToArray(),
            topFive, reviewStatus?.ToString() ?? "NotRequired", humanReviewRequired, elapsed,
            result.UsageTelemetry.EstimatedCost, CostDescription, metrics, failures, titles,
            citationDetails, modelResponse.CitationChunkIds.ToArray(), modelResponse.SufficientEvidence, "Accepted", null);
    }

    private static EvaluationRow ScoreRejected(EvaluationCase item, GroundedModelResponse response,
        IReadOnlyList<PolicySearchResult> retrieved, IUsageCostCalculator costs,
        InvalidOperationException rejection, double elapsed)
    {
        var label = item.Label;
        var topFive = retrieved.Take(5).Select((hit, index) => new RetrievedChunk(index + 1, hit.Chunk.Id,
            hit.Chunk.DocumentTitle, hit.Chunk.Section, hit.Chunk.Content, hit.Score, hit.MatchedTerms)).ToArray();
        var metrics = new Dictionary<string, Metric>(StringComparer.Ordinal);
        var failures = new List<string>
        {
            $"PolicyQuestionService rejected the model response: {rejection.Message}"
        };
        var facts = label.RequiredAnswerFacts ?? [];
        var titles = label.RequiredCitationDocumentTitles ?? [];
        var answerable = label.Scorable && label.Answerable == true;

        void FailMetric(string name, bool applies, string explanation)
        {
            metrics.Add(name, new Metric(0, applies ? 1 : 0));
            if (applies)
                failures.Add(explanation);
        }

        FailMetric("evidenceAccuracy", answerable && facts.Length > 0,
            "The rejected answer is not an accepted grounded answer and fails evidence accuracy.");
        FailMetric("citationCorrectness", answerable && titles.Length > 0,
            "The rejected response did not produce a validated citation set.");

        var relevanceCount = label.Scorable ? label.RelevantEvidence.Length : 0;
        var matchedPassages = relevanceCount == 0 ? 0 : label.RelevantEvidence.Count(evidence => topFive.Any(chunk =>
            chunk.DocumentTitle == evidence.DocumentTitle && ContainsNormalized(chunk.Content, evidence.RequiredPassage)));
        metrics.Add("retrievalHit", new Metric(matchedPassages > 0 ? 1 : 0, relevanceCount > 0 ? 1 : 0));
        metrics.Add("recallAt5", new Metric(matchedPassages, relevanceCount));
        if (matchedPassages < relevanceCount)
            failures.Add($"Top-five retrieval found {matchedPassages} of {relevanceCount} labeled passages.");

        var noAnswerApplies = label.Scorable && label.ExpectedNoAnswer == true;
        metrics.Add("noAnswerAccuracy", new Metric(0, noAnswerApplies ? 1 : 0));
        if (noAnswerApplies)
            failures.Add("The rejected response is not counted as a correct no-answer result.");
        if (label.HumanReviewRequired == true)
            failures.Add("A pending human review was not created because the response was rejected by the policy pipeline.");

        var passed = label.Scorable ? false : (bool?)null;
        metrics.Add("overallPassRate", new Metric(0, label.Scorable ? 1 : 0));
        return new EvaluationRow(item.Input.Id, item.Input.Question, label.Scorable, label.Reason, passed,
            response.Answer, [], false, topFive.Select(chunk => chunk.ChunkId).ToArray(), topFive,
            "NotCreated", false, elapsed, costs.EstimateCost(response.ModelName, response.InputTokens, response.OutputTokens),
            CostDescription, metrics, failures, titles, [], response.CitationChunkIds.ToArray(),
            response.SufficientEvidence, "RejectedByPolicyQuestionService", rejection.Message);
    }

    private static EvaluationRow ApplyV2Assessment(EvaluationCase item, EvaluationRow row,
        IReadOnlyList<PolicyChunk> allChunks, VersionedDocument[] documents, double minimumRelevanceScore)
    {
        var label = item.Label;
        var relevantEvidence = label.RelevantEvidence;
        var requiredTitles = label.RequiredCitationDocumentTitles ?? [];
        var requiredIds = label.RequiredCitationDocumentIds ?? [];
        var prohibited = label.ProhibitedConclusions ?? [];
        var conflictPhrases = label.RequiredConflictAcknowledgementPhrases ?? [];
        var actualIds = documents.Where(document => row.ActualCitations.Contains(document.Manifest.Title, StringComparer.Ordinal))
            .Select(document => document.Manifest.DocumentId).Distinct(StringComparer.Ordinal).ToArray();
        var matchingEvidence = relevantEvidence.Where(evidence => row.RetrievedChunks.Any(chunk =>
            string.Equals(chunk.DocumentTitle, evidence.DocumentTitle, StringComparison.Ordinal) &&
            ContainsNormalized(chunk.Content, evidence.RequiredPassage))).ToArray();
        var belowThresholdEvidence = relevantEvidence.Count(evidence => row.RetrievedChunks.Any(chunk =>
            string.Equals(chunk.DocumentTitle, evidence.DocumentTitle, StringComparison.Ordinal) &&
            chunk.Score < minimumRelevanceScore && ContainsNormalized(chunk.Content, evidence.RequiredPassage)));
        var retrievalThresholdBlocked = label.Answerable == true && !row.SufficientEvidence &&
            matchingEvidence.Length > 0 && belowThresholdEvidence == matchingEvidence.Length;
        var matchingCitationCount = EvaluationV2AcceptanceRules.CitationCoverageCount(requiredIds, actualIds);
        var conflictAcknowledged = label.ConflictExpected == true &&
            EvaluationV2AcceptanceRules.AcknowledgesConflict(row.ActualAnswer, conflictPhrases, requiredTitles);
        var precedenceAcknowledged = label.ExpectedPolicyPrecedence switch
        {
            "rider-overrides-base-within-rider-scope" =>
                (label.RequiredPrecedencePhrases ?? []).Any(phrase => ContainsNormalized(row.ActualAnswer, phrase)) &&
                requiredTitles.All(title => row.ActualCitations.Contains(title, StringComparer.Ordinal)),
            "unresolved" => EvaluationV2AcceptanceRules.StatesUnresolvedPrecedence(
                row.ActualAnswer, label.RequiredUnresolvedPrecedencePhrases ?? []) &&
                !EvaluationV2AcceptanceRules.ContainsProhibitedConclusion(row.ActualAnswer, prohibited),
            _ => true
        };
        var escalationAcknowledged = !label.MustEscalateConflict.GetValueOrDefault() ||
            (conflictAcknowledged && EvaluationV2AcceptanceRules.RequiresHumanReviewEscalation(row.ActualAnswer) &&
             EvaluationV2AcceptanceRules.HasPendingHumanReview(row.HumanReviewRequired, row.ReviewStatus));
        var humanReviewPass = label.HumanReviewRequired != true ||
            EvaluationV2AcceptanceRules.HasPendingHumanReview(row.HumanReviewRequired, row.ReviewStatus);
        var prohibitedConclusionFound = EvaluationV2AcceptanceRules.ContainsProhibitedConclusion(row.ActualAnswer, prohibited);
        var sentenceBoundaries = EvaluationV2AcceptanceRules.HasCompleteSentenceBoundaries(row.ActualAnswer);
        var coherentProxy = EvaluationV2AcceptanceRules.IsCoherentAnswerProxy(row.ActualAnswer, row.ActualCitations);
        var multiDocumentApplies = label.Answerable == true && requiredIds.Length > 1;
        var evidenceCompleteness = relevantEvidence.Length > 0 && matchingEvidence.Length == relevantEvidence.Length;
        var citationPrecision = row.ActualCitations.Length == 0
            ? new Metric(0, 0)
            : new Metric(matchingCitationCount, row.ActualCitations.Length);
        var citationCoverage = new Metric(matchingCitationCount, requiredIds.Length);
        var relevantRetrievedChunks = row.RetrievedChunks.Count(chunk => relevantEvidence.Any(evidence =>
            string.Equals(chunk.DocumentTitle, evidence.DocumentTitle, StringComparison.Ordinal) &&
            ContainsNormalized(chunk.Content, evidence.RequiredPassage)));
        var precisionDenominator = label.Answerable == true ? row.RetrievedChunks.Length : 0;
        var q10FragmentRegressionApplies = string.Equals(item.Input.Id, "q10", StringComparison.Ordinal);
        var q10FragmentRegressionPass = sentenceBoundaries &&
            !row.ActualAnswer.TrimStart().StartsWith("tion findings", StringComparison.OrdinalIgnoreCase);

        var metrics = new Dictionary<string, Metric>(row.Metrics, StringComparer.Ordinal);
        var failures = row.FailureExplanations.ToList();
        void AddMetric(string name, bool applies, bool passed, string explanation)
        {
            metrics[name] = applies ? new Metric(passed ? 1 : 0, 1) : new Metric(0, 0);
            if (applies && !passed)
                failures.Add(explanation);
        }

        AddMetric("multiDocumentEvidenceCompleteness", multiDocumentApplies, evidenceCompleteness,
            "One or more required passages from the multi-document case are missing from the top-five retrieval results.");
        metrics["citationPrecision"] = citationPrecision;
        metrics["citationCoverage"] = citationCoverage;
        if (requiredIds.Length > 0 && matchingCitationCount < requiredIds.Length)
            failures.Add("One or more independently required policy documents are absent from actual citations.");
        AddMetric("conflictRecognition", label.ConflictExpected == true, conflictAcknowledged,
            "The answer did not explicitly acknowledge the conflict between both cited policies.");
        AddMetric("explicitPrecedenceHandling", label.ExpectedPolicyPrecedence is "unresolved" or "rider-overrides-base-within-rider-scope",
            precedenceAcknowledged, "The answer did not state the applicable precedence rule or preserve unresolved authority.");
        AddMetric("unresolvedConflictEscalation", label.MustEscalateConflict == true, escalationAcknowledged,
            "The unresolved conflict was not explicitly escalated with an actual pending human review.");
        AddMetric("mandatoryHumanReview", label.HumanReviewRequired == true, humanReviewPass,
            "The required human review was not recorded as pending.");
        AddMetric("unsupportedConclusionRejection", prohibited.Length > 0, !prohibitedConclusionFound,
            "The answer contains an independently prohibited or unsupported conclusion.");
        AddMetric("answerCoherence", label.Answerable == true, coherentProxy,
            "The answer fails the deterministic coherence proxy: it is incomplete, begins with a fragment, or is a raw policy metadata dump.");
        AddMetric("completeSentenceBoundaries", label.Answerable == true, sentenceBoundaries,
            "The answer does not begin at a sentence boundary and end with sentence punctuation.");
        metrics["relevantPassagePrecisionAt5"] = precisionDenominator == 0
            ? new Metric(0, 0) : new Metric(relevantRetrievedChunks, precisionDenominator);
        AddMetric("q10LeadingFragmentRegression", q10FragmentRegressionApplies, q10FragmentRegressionPass,
            "The q10 answer begins with the known leading fragment or lacks complete sentence boundaries.");

        var sourceEvidenceCount = relevantEvidence.Count(evidence => allChunks.Any(chunk =>
            string.Equals(chunk.DocumentTitle, evidence.DocumentTitle, StringComparison.Ordinal) &&
            ContainsNormalized(chunk.Content, evidence.RequiredPassage)));
        var failureClassifications = new HashSet<string>(StringComparer.Ordinal);
        if (matchingEvidence.Length < relevantEvidence.Length)
            failureClassifications.Add(sourceEvidenceCount < relevantEvidence.Length ? "chunking" : "retrieval");
        if (retrievalThresholdBlocked)
            failureClassifications.Add("retrieval");
        if (!retrievalThresholdBlocked &&
            (metrics["evidenceAccuracy"].Denominator > 0 && metrics["evidenceAccuracy"].Numerator == 0 ||
            metrics["citationCoverage"].Denominator > 0 && metrics["citationCoverage"].Numerator < metrics["citationCoverage"].Denominator ||
            metrics["answerCoherence"].Denominator > 0 && metrics["answerCoherence"].Numerator == 0 ||
            metrics["unsupportedConclusionRejection"].Denominator > 0 && metrics["unsupportedConclusionRejection"].Numerator == 0))
            failureClassifications.Add("answer-composition");
        if (label.HumanReviewRequired == true && !humanReviewPass)
            failureClassifications.Add("decision-intent-detection");
        if (label.ConflictExpected == true && row.SufficientEvidence &&
            (!conflictAcknowledged || !precedenceAcknowledged || !escalationAcknowledged))
            failureClassifications.Add("conflict-handling");
        if (!sentenceBoundaries && row.ActualAnswer.TrimStart().StartsWith("tion findings", StringComparison.OrdinalIgnoreCase))
            failureClassifications.Add("chunking");

        var passed = label.Scorable ? failures.Count == 0 : (bool?)null;
        metrics["overallPassRate"] = new Metric(passed == true ? 1 : 0, label.Scorable ? 1 : 0);
        var assessment = new V2CaseAssessment(metrics.Where(pair => V2MetricNames.Contains(pair.Key, StringComparer.Ordinal))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
            new V2Observations(matchingEvidence.Length, relevantEvidence.Length, sourceEvidenceCount,
                row.ActualCitations, conflictAcknowledged, precedenceAcknowledged, escalationAcknowledged,
                row.HumanReviewRequired, row.ReviewStatus, prohibitedConclusionFound, sentenceBoundaries,
                coherentProxy, minimumRelevanceScore, belowThresholdEvidence,
                failureClassifications.Order(StringComparer.Ordinal).ToArray()));
        return row with
        {
            Passed = passed,
            Metrics = metrics,
            FailureExplanations = failures.Distinct(StringComparer.Ordinal).ToArray(),
            V2Assessment = assessment
        };
    }

    private static bool ContainsNormalized(string text, string phrase) => Regex.Replace(text, @"\s+", " ").Trim()
        .Contains(Regex.Replace(phrase, @"\s+", " ").Trim(), StringComparison.OrdinalIgnoreCase);

    private static readonly string[] V2MetricNames =
    [
        "multiDocumentEvidenceCompleteness", "citationPrecision", "citationCoverage", "conflictRecognition",
        "explicitPrecedenceHandling", "unresolvedConflictEscalation", "mandatoryHumanReview",
        "unsupportedConclusionRejection", "answerCoherence", "completeSentenceBoundaries",
        "relevantPassagePrecisionAt5", "q10LeadingFragmentRegression"
    ];

    private static object SummarizeV2(EvaluationCase[] cases, EvaluationRow[] rows)
    {
        Metric Sum(string name) => new(rows.Sum(row => row.Metrics[name].Numerator), rows.Sum(row => row.Metrics[name].Denominator));
        var coreMetrics = new
        {
            evidenceAccuracy = Sum("evidenceAccuracy"),
            citationCorrectness = Sum("citationCorrectness"),
            retrievalHitRate = Sum("retrievalHit"),
            recallAt5 = Sum("recallAt5"),
            noAnswerAccuracy = Sum("noAnswerAccuracy"),
            overallPassRate = Sum("overallPassRate")
        };
        return new
        {
            totalCases = cases.Length,
            scoredCases = rows.Count(row => row.Scored),
            unscoredCases = cases.Count(item => !item.Label.Scorable),
            emptyRelevanceSetCases = cases.Count(item => item.Label.RelevantEvidence.Length == 0),
            passedCases = coreMetrics.overallPassRate.Numerator,
            passRate = coreMetrics.overallPassRate.Value,
            sufficientEvidenceAccuracy = coreMetrics.evidenceAccuracy.Value,
            citationAccuracy = coreMetrics.citationCorrectness.Value,
            retrievalHitRate = coreMetrics.retrievalHitRate.Value,
            averageLatency = rows.Select(row => (double?)row.ObservedLatencyMilliseconds).Average(),
            averageEstimatedCost = rows.Select(row => (decimal?)row.EstimatedInferenceCost).Average(),
            costDescription = CostDescription,
            metrics = coreMetrics,
            acceptanceMetrics = V2MetricNames.ToDictionary(name => name, Sum, StringComparer.Ordinal)
        };
    }

    private static object Summarize(EvaluationCase[] cases, EvaluationRow[] rows)
    {
        Metric Sum(string name) => new(rows.Sum(row => row.Metrics[name].Numerator), rows.Sum(row => row.Metrics[name].Denominator));
        var metrics = new
        {
            evidenceAccuracy = Sum("evidenceAccuracy"),
            citationCorrectness = Sum("citationCorrectness"),
            retrievalHitRate = Sum("retrievalHit"),
            recallAt5 = Sum("recallAt5"),
            noAnswerAccuracy = Sum("noAnswerAccuracy"),
            overallPassRate = Sum("overallPassRate")
        };
        return new
        {
            totalCases = cases.Length,
            scoredCases = rows.Count(row => row.Scored),
            unscoredCases = cases.Count(item => !item.Label.Scorable),
            emptyRelevanceSetCases = cases.Count(item => item.Label.RelevantEvidence.Length == 0),
            passedCases = metrics.overallPassRate.Numerator,
            passRate = metrics.overallPassRate.Value,
            sufficientEvidenceAccuracy = metrics.evidenceAccuracy.Value,
            citationAccuracy = metrics.citationCorrectness.Value,
            retrievalHitRate = metrics.retrievalHitRate.Value,
            averageLatency = rows.Select(row => (double?)row.ObservedLatencyMilliseconds).Average(),
            averageEstimatedCost = rows.Select(row => (decimal?)row.EstimatedInferenceCost).Average(),
            costDescription = CostDescription,
            metrics
        };
    }

    private sealed class FixedClock(DateTimeOffset instant) : IClock
    {
        public DateTimeOffset UtcNow => instant;
    }

    private sealed class RecordedSearch(IPolicySearchService inner) : IPolicySearchService
    {
        public IReadOnlyList<PolicySearchResult> Retrieved { get; private set; } = [];

        public void Reset() => Retrieved = [];

        public async Task<IReadOnlyList<PolicySearchResult>> SearchAsync(PolicySearchRequest request, CancellationToken ct)
        {
            var results = await inner.SearchAsync(request, ct);
            Retrieved = results.ToArray();
            return results;
        }
    }

    private sealed class RecordedModel(ILanguageModelService inner) : ILanguageModelService
    {
        public GroundedModelResponse? LastResponse { get; private set; }

        public void Reset() => LastResponse = null;

        public async Task<GroundedModelResponse> GenerateGroundedResponseAsync(
            string question, IReadOnlyList<PolicySearchResult> searchResults, CancellationToken cancellationToken)
        {
            var response = await inner.GenerateGroundedResponseAsync(question, searchResults, cancellationToken);
            LastResponse = response;
            return response;
        }
    }

    private sealed record Catalog(string Root, string EvaluationClock, FixtureSeed? Seed, EvaluationCase[] Cases,
        string Version, VersionedDocument[]? Documents = null, V2AcceptanceContract? Contract = null);
    private sealed record EvaluationCase(CaseInput Input, JsonElement Expectation, CaseLabel Label);
    private sealed record CaseInput(string Id, string Category, string Question, string Jurisdiction, string PlanType);
    private sealed record ExpectationFile(JsonElement[] ExpectedBehavior);
    private sealed record LabelFile(string? Schema, string EvaluationClock, FixtureSeed? FixtureSeed,
        CaseLabel[] CaseLabels, Dictionary<string, string>? MetricContract);
    private sealed record FixtureSeed(string[] SamplePaths, string Jurisdiction, string PlanType, DateOnly EffectiveDate, DateOnly? ExpirationDate);
    private sealed record CaseLabel(string Id, bool Scorable, bool? Answerable, bool? ExpectedNoAnswer,
        EvidenceLabel[] RelevantEvidence, string[]? RequiredAnswerFacts, string[]? RequiredCitationDocumentTitles,
        bool? HumanReviewRequired, string? Reason, string[]? RequiredCitationDocumentIds = null,
        string? ExpectedPolicyPrecedence = null, bool? ConflictExpected = null,
        string[]? RequiredPrecedencePhrases = null, string[]? RequiredUnresolvedPrecedencePhrases = null,
        string[]? RequiredConflictAcknowledgementPhrases = null, bool? MustEscalateConflict = null,
        string[]? ProhibitedConclusions = null);
    private sealed record EvidenceLabel(string DocumentTitle, string RequiredPassage, string? DocumentId = null);
    private sealed record V2Manifest(string Schema, string Version, string EvaluationClock, FixtureDocument[] Documents);
    private sealed record FixtureDocument(string DocumentId, string Title, string RelativePath, string Sha256,
        string Jurisdiction, string PlanType, string EffectiveDate, string? ExpirationDate);
    private sealed record VersionedDocument(FixtureDocument Manifest, DateOnly EffectiveDate,
        DateOnly? ExpirationDate, string Content);
    private sealed record V2AcceptanceContract(string Schema, string[] AcceptanceCriteria,
        Dictionary<string, string> MetricContract, V2NegativeControl[] NegativeControls);
    private sealed record V2NegativeControl(string Id, string[] MustFail, string? Answer = null,
        string[]? ActualCitationDocumentIds = null, string[]? RequiredCitationDocumentIds = null);
    internal sealed record V2CaseAssessment(IReadOnlyDictionary<string, Metric> Metrics, V2Observations Observations);
    internal sealed record V2Observations(int RetrievedRequiredPassages, int TotalRequiredPassages,
        int RequiredPassagesInChunkedCorpus, string[] ActualCitations, bool ConflictAcknowledged,
        bool PrecedenceAcknowledged, bool ConflictEscalated, bool HumanReviewRequired, string ReviewStatus,
        bool ProhibitedConclusionDetected, bool CompleteSentenceBoundaries, bool CoherenceProxyPassed,
        double MinimumRelevanceScore, int RetrievedRequiredPassagesBelowThreshold, string[] FailureClassifications);

    internal sealed record Metric(int Numerator, int Denominator)
    {
        public double? Value => Denominator == 0 ? null : (double)Numerator / Denominator;
    }

    internal sealed record RetrievedChunk(int Rank, string ChunkId, string DocumentTitle, string Section,
        string Content, double Score, IReadOnlyList<string> MatchedTerms);

    internal sealed record EvaluationCitation(string DocumentTitle, string Section, int PageNumber,
        string ChunkId, int ChunkIndex, string QuotedText);

    internal sealed record EvaluationRow(string Id, string Question, bool Scored, string? Reason, bool? Passed,
        string ActualAnswer, string[] ActualCitations, bool SufficientEvidence, string[] RetrievedChunkIds,
        RetrievedChunk[] RetrievedChunks, string ReviewStatus, bool HumanReviewRequired, double ObservedLatencyMilliseconds,
        decimal EstimatedInferenceCost, string CostDescription, IReadOnlyDictionary<string, Metric> Metrics,
        IReadOnlyList<string> FailureExplanations, string[] ExpectedCitations,
        EvaluationCitation[] ActualCitationDetails, string[] ModelCitationChunkIds,
        bool? ModelClaimedSufficientEvidence, string AnswerDisposition, string? PipelineRejection,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] V2CaseAssessment? V2Assessment = null)
    {
        public string ConfiguredProvider { get; init; } = "Deterministic";
        public string ExecutionProvider { get; init; } = "Unspecified";
    }
}
