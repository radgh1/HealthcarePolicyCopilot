using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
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

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options => options.OperationFilter<RequestExamplesOperationFilter>());
builder.Services.AddHealthChecks();
builder.Services.AddPolicyCopilotLocalMvp(builder.Configuration);

var app = builder.Build();
var evaluationOverrides = builder.Services.Where(descriptor =>
    descriptor.ServiceType == typeof(IPolicySearchService) ||
    descriptor.ServiceType == typeof(ILanguageModelService)).ToArray();
var evaluation = new LocalEvaluation(app.Environment.ContentRootPath, app.Configuration, evaluationOverrides);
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
        pendingReviews = allReviews.Count(x => x.ReviewStatus == ReviewStatus.Pending),
        approvedReviews = allReviews.Count(x => x.ReviewStatus == ReviewStatus.Approved),
        rejectedReviews = allReviews.Count(x => x.ReviewStatus == ReviewStatus.Rejected),
        averageTotalLatency = results.Count == 0 ? 0 : results.Average(x => x.GroundedAnswer.TotalLatencyMilliseconds),
        estimatedTotalCost = results.Sum(x => x.GroundedAnswer.EstimatedCost),
        recentQuestions = results.Take(5).Select(x => new { x.Question.Id, x.Question.Question, x.Question.SubmittedAt, x.GroundedAnswer.SufficientEvidence }),
        recentDocuments = docs.OrderByDescending(x => x.UploadedAt).Take(5),
        pendingReviewItems = allReviews.Where(x => x.ReviewStatus == ReviewStatus.Pending).Take(5),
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

app.MapGet("/api/evaluations", async (CancellationToken ct) => Results.Ok(await evaluation.ListAsync(ct)))
    .WithSummary("List local evaluation cases");
app.MapPost("/api/evaluations/run", async (CancellationToken ct) => Results.Ok(await evaluation.RunAllAsync(ct)))
    .WithSummary("Run all deterministic evaluations");
app.MapPost("/api/evaluations/{id}/run", async Task<IResult> (string id, CancellationToken ct) =>
{
    var result = await evaluation.RunOneAsync(id, ct);
    return result is null ? Results.NotFound() : Results.Ok(result);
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
    retrievalResultCount = x.UsageTelemetry.RetrievedChunkCount,
    model = x.GroundedAnswer.ModelName,
    totalLatency = x.GroundedAnswer.TotalLatencyMilliseconds,
    estimatedCost = x.GroundedAnswer.EstimatedCost,
    reviewStatus = x.Recommendation?.ReviewStatus.ToString() ?? "NotRequired"
};

public partial class Program;

internal sealed class LocalEvaluation(string contentRoot, IConfiguration configuration, ServiceDescriptor[] overrides)
{
    private const string DatasetPath = "evals/dataset.jsonl";
    private const string ExpectationsPath = "evals/expected-results.json";
    private const string LabelsPath = "evals/relevance-labels.json";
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
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<object> ListAsync(CancellationToken ct)
    {
        var catalog = await LoadAsync(ct);
        return new
        {
            catalog.EvaluationClock,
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

    public async Task<object> RunAllAsync(CancellationToken ct)
    {
        var catalog = await LoadAsync(ct);
        var rows = await RunAsync(catalog, catalog.Cases, ct);
        return new { catalog.EvaluationClock, results = rows, summary = Summarize(catalog.Cases, rows) };
    }

    public async Task<EvaluationRow?> RunOneAsync(string id, CancellationToken ct)
    {
        var catalog = await LoadAsync(ct);
        var item = catalog.Cases.SingleOrDefault(item => item.Input.Id == id);
        return item is null ? null : (await RunAsync(catalog, [item], ct))[0];
    }

    private async Task<Catalog> LoadAsync(CancellationToken ct)
    {
        var root = FindRoot();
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
        if (!labels.FixtureSeed.SamplePaths.SequenceEqual(SamplePaths, StringComparer.Ordinal))
            throw new InvalidOperationException("The evaluation catalog must use the pinned sample policies.");

        var cases = inputs.Select(item => new EvaluationCase(item, expectationById[item.Id], labelById[item.Id])).ToArray();
        return new Catalog(root, labels.EvaluationClock, labels.FixtureSeed, cases);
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
                rows.Add(ScoreRejected(item, model.LastResponse, search.Retrieved, costs, exception, elapsed));
                continue;
            }

            var observedLatency = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            var modelResponse = model.LastResponse
                ?? throw new InvalidOperationException("The grounded-answer pipeline completed without recording its model response.");
            rows.Add(Score(item, result, search.Retrieved, observedLatency, modelResponse));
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
        foreach (var path in catalog.Seed.SamplePaths)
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
                catalog.Seed.Jurisdiction, catalog.Seed.PlanType, catalog.Seed.EffectiveDate, catalog.Seed.ExpirationDate,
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

    private static bool ContainsNormalized(string text, string phrase) => Regex.Replace(text, @"\s+", " ").Trim()
        .Contains(Regex.Replace(phrase, @"\s+", " ").Trim(), StringComparison.OrdinalIgnoreCase);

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

    private sealed record Catalog(string Root, string EvaluationClock, FixtureSeed Seed, EvaluationCase[] Cases);
    private sealed record EvaluationCase(CaseInput Input, JsonElement Expectation, CaseLabel Label);
    private sealed record CaseInput(string Id, string Category, string Question, string Jurisdiction, string PlanType);
    private sealed record ExpectationFile(JsonElement[] ExpectedBehavior);
    private sealed record LabelFile(string EvaluationClock, FixtureSeed FixtureSeed, CaseLabel[] CaseLabels);
    private sealed record FixtureSeed(string[] SamplePaths, string Jurisdiction, string PlanType, DateOnly EffectiveDate, DateOnly? ExpirationDate);
    private sealed record CaseLabel(string Id, bool Scorable, bool? Answerable, bool? ExpectedNoAnswer,
        EvidenceLabel[] RelevantEvidence, string[]? RequiredAnswerFacts, string[]? RequiredCitationDocumentTitles,
        bool? HumanReviewRequired, string? Reason);
    private sealed record EvidenceLabel(string DocumentTitle, string RequiredPassage);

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
        bool? ModelClaimedSufficientEvidence, string AnswerDisposition, string? PipelineRejection);
}
