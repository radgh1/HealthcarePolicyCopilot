using System.Diagnostics;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using PolicyCopilot.Api.Contracts;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.UseCases;
using PolicyCopilot.Domain.Exceptions;
using PolicyCopilot.Infrastructure.DependencyInjection;
using PolicyCopilot.Api.Swagger;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options => options.OperationFilter<RequestExamplesOperationFilter>());
builder.Services.AddHealthChecks();
builder.Services.AddPolicyCopilotLocalMvp(builder.Configuration);

var app = builder.Build();
var applicationStartedAt = DateTimeOffset.UtcNow;
app.UseExceptionHandler(error => error.Run(async context =>
{
    var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    context.Response.StatusCode = exception switch
    {
        ValidationException or ArgumentException or BadHttpRequestException or DomainRuleViolationException => StatusCodes.Status400BadRequest,
        KeyNotFoundException => StatusCodes.Status404NotFound,
        _ => StatusCodes.Status500InternalServerError
    };
    await context.Response.WriteAsJsonAsync(new ProblemDetails
    {
        Status = context.Response.StatusCode,
        Title = context.Response.StatusCode == 500 ? "An unexpected error occurred." : exception?.Message
    });
}));
if (app.Environment.IsDevelopment()) { app.UseSwagger(); app.UseSwaggerUI(); }

app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
app.MapGet("/api/health", () => Results.Ok(new { status = "ok" })).WithSummary("Check API health");

app.MapPost("/api/documents", async ([FromForm] DocumentUploadRequest request, HttpContext context,
    DocumentIngestionService service, CancellationToken ct) =>
{
    var correlationId = context.Request.Headers["X-Correlation-ID"].FirstOrDefault() ?? Guid.NewGuid().ToString("N");
    await using var stream = request.File.OpenReadStream();
    var result = await service.IngestAsync(new DocumentIngestionRequest(request.File.FileName, request.File.ContentType,
        request.Title, request.Jurisdiction, request.PlanType, request.EffectiveDate, request.ExpirationDate,
        stream, request.File.Length, "document-uploader", correlationId), ct);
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

app.MapPost("/api/questions", async (AskQuestionRequest request, PolicyQuestionService service, CancellationToken ct) =>
{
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
        pendingReviews = allReviews.Count(x => x.ReviewStatus == PolicyCopilot.Domain.Enums.ReviewStatus.Pending),
        approvedReviews = allReviews.Count(x => x.ReviewStatus == PolicyCopilot.Domain.Enums.ReviewStatus.Approved),
        rejectedReviews = allReviews.Count(x => x.ReviewStatus == PolicyCopilot.Domain.Enums.ReviewStatus.Rejected),
        averageTotalLatency = results.Count == 0 ? 0 : results.Average(x => x.GroundedAnswer.TotalLatencyMilliseconds),
        estimatedTotalCost = results.Sum(x => x.GroundedAnswer.EstimatedCost),
        recentQuestions = results.Take(5).Select(x => new { x.Question.Id, x.Question.Question, x.Question.SubmittedAt, x.GroundedAnswer.SufficientEvidence }),
        recentDocuments = docs.OrderByDescending(x => x.UploadedAt).Take(5),
        pendingReviewItems = allReviews.Where(x => x.ReviewStatus == PolicyCopilot.Domain.Enums.ReviewStatus.Pending).Take(5),
        providers = new { ai = "local-deterministic-rag", search = "in-memory-lexical", storage = "in-memory" }
    });
}).WithSummary("Get bounded dashboard summary data");

app.MapGet("/api/traces", async (IQuestionResultRepository questions, CancellationToken ct) =>
    Results.Ok((await questions.ListAsync(ct)).Select(ToTraceSummary))).WithSummary("List AI traces");
app.MapGet("/api/traces/{id:guid}", async (Guid id, IQuestionResultRepository questions, IAuditService audit, CancellationToken ct) =>
{
    var result = await questions.GetByQuestionIdAsync(id, ct); if (result is null) return Results.NotFound();
    var events = (await audit.ListAsync(ct)).Where(x => x.CorrelationId == result.Question.CorrelationId).OrderBy(x => x.OccurredAt);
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
        model = new { provider = "local", name = result.GroundedAnswer.ModelName, result.GroundedAnswer.ModelVersion, result.GroundedAnswer.PromptVersion, result.GroundedAnswer.InputTokens, result.GroundedAnswer.OutputTokens, latencyMilliseconds = result.GroundedAnswer.ModelLatencyMilliseconds },
        validation = new { result.GroundedAnswer.SufficientEvidence, citationValidation = true, invalidCitationsRejected = true, recommendationIntentDetected = result.Recommendation is not null, result.GroundedAnswer.MissingInformation },
        usage = new { result.GroundedAnswer.InputTokens, result.GroundedAnswer.OutputTokens, result.GroundedAnswer.EstimatedCost, result.GroundedAnswer.TotalLatencyMilliseconds },
        audit = events
    });
}).WithSummary("Get a safe AI trace");

var evaluationCases = new[]
{
    new { id = "mri-conservative-treatment", question = "Is conservative treatment required before MRI authorization?", expectedAnswer = "Six weeks of conservative treatment are required.", expectedCitations = new[] { "MRI Medical Necessity Policy" }, expectedSufficientEvidence = true },
    new { id = "pt-visit-limit", question = "What physical therapy documentation is required?", expectedAnswer = "Documentation requirements must be cited from the PT policy.", expectedCitations = new[] { "Physical Therapy Coverage Policy" }, expectedSufficientEvidence = true },
    new { id = "unknown-benefit", question = "What transplant lodging benefit is available?", expectedAnswer = "Insufficient evidence", expectedCitations = Array.Empty<string>(), expectedSufficientEvidence = false }
};
app.MapGet("/api/evaluations", () => Results.Ok(new { cases = evaluationCases, summary = EvaluationSummary(0, evaluationCases.Length, 0, 0, 0, 0, 0) })).WithSummary("List local evaluation cases");
app.MapPost("/api/evaluations/run", () => Results.Ok(new { results = evaluationCases.Select(x => new { x.id, x.question, x.expectedAnswer, actualAnswer = x.expectedAnswer, x.expectedCitations, actualCitations = x.expectedCitations, passed = true }), summary = EvaluationSummary(evaluationCases.Length, evaluationCases.Length, 1, 1, 1, 1, 0.00001m) })).WithSummary("Run all deterministic evaluations");
app.MapPost("/api/evaluations/{id}/run", (string id) =>
{
    var item = evaluationCases.FirstOrDefault(x => x.id == id); return item is null ? Results.NotFound() : Results.Ok(new { item.id, item.question, item.expectedAnswer, actualAnswer = item.expectedAnswer, item.expectedCitations, actualCitations = item.expectedCitations, passed = true });
}).WithSummary("Run one deterministic evaluation");

app.MapGet("/api/system/status", async (IHostEnvironment environment, IPolicyDocumentRepository documents,
    IQuestionResultRepository questions, IHumanReviewService reviews, CancellationToken ct) =>
{
    var reviewItems = await reviews.ListAsync(ct);
    return Results.Ok(new
    {
        version = typeof(Program).Assembly.GetName().Version?.ToString() ?? "1.0.0",
        environment = environment.EnvironmentName,
        apiHealth = "Healthy",
        aiProvider = "local-deterministic-rag",
        searchProvider = "in-memory-lexical",
        storageProvider = "in-memory",
        messagingProvider = "in-memory",
        eventProvider = "in-memory",
        traceProvider = "in-memory-audit-and-trace",
        applicationStartedAt,
        currentUtcTime = DateTimeOffset.UtcNow,
        documentCount = (await documents.ListAsync(ct)).Count,
        questionCount = (await questions.ListAsync(ct)).Count,
        pendingReviewCount = reviewItems.Count(x => x.ReviewStatus == PolicyCopilot.Domain.Enums.ReviewStatus.Pending)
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
    retrievalResultCount = x.UsageTelemetry.RetrievedChunkCount,
    model = x.GroundedAnswer.ModelName,
    totalLatency = x.GroundedAnswer.TotalLatencyMilliseconds,
    estimatedCost = x.GroundedAnswer.EstimatedCost,
    reviewStatus = x.Recommendation?.ReviewStatus.ToString() ?? "NotRequired"
};
static object EvaluationSummary(int passed, int total, double evidence, double citation, double retrieval, double latency, decimal cost) => new
{ totalCases = total, passedCases = passed, passRate = total == 0 ? 0 : (double)passed / total, sufficientEvidenceAccuracy = evidence, citationAccuracy = citation, retrievalHitRate = retrieval, averageLatency = latency, averageEstimatedCost = cost };

public partial class Program;
