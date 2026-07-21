using System.Diagnostics;
using Azure.Core;
using Azure.Identity;
using Microsoft.AspNetCore.Mvc;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using PolicyCopilot.Api.Contracts;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.UseCases;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Models;
using PolicyCopilot.Infrastructure.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHealthChecks();

builder.Services.AddPolicyCopilotLocalMvp();

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("PolicyCopilot.Api"))
    .WithTracing(tracing =>
    {
        tracing
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation();
    });

// Placeholder registration to align with secure Azure-ready architecture.
builder.Services.AddSingleton<TokenCredential>(_ => new DefaultAzureCredential());

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));

app.MapPost("/api/documents", async (
    [FromForm] DocumentUploadRequest request,
    IPolicyDocumentRepository documentRepository,
    IPolicyChunkRepository chunkRepository,
    IDocumentStorage documentStorage,
    IDocumentTextExtractor textExtractor,
    IDocumentChunker documentChunker,
    IEventPublisher eventPublisher,
    IClock clock,
    CancellationToken cancellationToken) =>
{
    const long maxFileSize = 10 * 1024 * 1024;
    var allowedContentTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf",
        "text/plain",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
    };

    if (request.File.Length == 0 || request.File.Length > maxFileSize)
    {
        return Results.BadRequest("File size must be greater than 0 and <= 10 MB.");
    }

    if (!allowedContentTypes.Contains(request.File.ContentType))
    {
        return Results.BadRequest("Unsupported file type.");
    }

    using var fileStream = request.File.OpenReadStream();
    var blobUri = await documentStorage.UploadAsync(
        request.File.FileName,
        request.File.ContentType,
        fileStream,
        cancellationToken);

    if (fileStream.CanSeek)
    {
        fileStream.Seek(0, SeekOrigin.Begin);
    }

    var text = await textExtractor.ExtractTextAsync(fileStream, request.File.ContentType, cancellationToken);

    var document = new PolicyDocument(
        Guid.NewGuid(),
        request.File.FileName,
        request.Title,
        request.File.ContentType,
        clock.UtcNow,
        request.EffectiveDate,
        request.ExpirationDate,
        PolicyDocumentStatus.Active,
        blobUri,
        request.Jurisdiction,
        request.PlanType);

    await documentRepository.AddAsync(document, cancellationToken);

    var chunks = documentChunker.Chunk(
        document.Id,
        text,
        request.Jurisdiction,
        request.PlanType,
        request.EffectiveDate,
        request.ExpirationDate);
    await chunkRepository.AddRangeAsync(chunks, cancellationToken);

    var correlationId = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");

    await eventPublisher.PublishEventAsync(
        new PolicyCopilot.Application.Messaging.PolicyDocumentUploaded(
            document.Id,
            correlationId,
            Guid.NewGuid().ToString("N")),
        correlationId,
        Guid.NewGuid().ToString("N"),
        cancellationToken);

    await eventPublisher.PublishEventAsync(
        new PolicyCopilot.Application.Messaging.PolicyDocumentIndexed(
            document.Id,
            correlationId,
            Guid.NewGuid().ToString("N")),
        correlationId,
        Guid.NewGuid().ToString("N"),
        cancellationToken);

    return Results.Created($"/api/documents/{document.Id}", new
    {
        document.Id,
        document.FileName,
        document.Title,
        chunkCount = chunks.Count,
        correlationId
    });
});

app.MapGet("/api/documents", async (
    IPolicyDocumentRepository repository,
    CancellationToken cancellationToken) =>
{
    var docs = await repository.ListAsync(cancellationToken);
    var response = docs
        .Select(x => new DocumentSummaryResponse(
            x.Id,
            x.FileName,
            x.Title,
            x.Jurisdiction,
            x.PlanType,
            x.UploadedAt))
        .ToList();

    return Results.Ok(response);
});

app.MapPost("/api/questions", async (
    AskQuestionRequest request,
    PolicyQuestionService service,
    CancellationToken cancellationToken) =>
{
    var result = await service.EvaluateAsync(
        new EvaluatePolicyQuestionRequest(
            request.Question,
            request.UserId,
            request.CorrelationId,
            request.Jurisdiction,
            request.PlanType),
        cancellationToken);

    return Results.Ok(result);
});

app.MapGet("/api/questions/{id:guid}", async (
    Guid id,
    IQuestionResultRepository repository,
    CancellationToken cancellationToken) =>
{
    var result = await repository.GetByQuestionIdAsync(id, cancellationToken);
    return result is null ? Results.NotFound() : Results.Ok(result);
});

app.MapGet("/api/reviews", async (IHumanReviewService reviewService, CancellationToken cancellationToken) =>
{
    var reviews = await reviewService.ListAsync(cancellationToken);
    return Results.Ok(reviews);
});

app.MapGet("/api/reviews/{id:guid}", async (Guid id, IHumanReviewService reviewService, CancellationToken cancellationToken) =>
{
    var review = await reviewService.GetByIdAsync(id, cancellationToken);
    return review is null ? Results.NotFound() : Results.Ok(review);
});

app.MapPost("/api/reviews/{id:guid}/approve", async (
    Guid id,
    ReviewDecisionRequest request,
    IHumanReviewService reviewService,
    CancellationToken cancellationToken) =>
{
    var review = await reviewService.ApproveAsync(
        id,
        request.ReviewerId,
        request.ReviewerRole,
        request.Comments,
        request.CorrelationId,
        cancellationToken);

    return Results.Ok(review);
});

app.MapPost("/api/reviews/{id:guid}/reject", async (
    Guid id,
    ReviewDecisionRequest request,
    IHumanReviewService reviewService,
    CancellationToken cancellationToken) =>
{
    var review = await reviewService.RejectAsync(
        id,
        request.ReviewerId,
        request.ReviewerRole,
        request.Comments,
        request.CorrelationId,
        cancellationToken);

    return Results.Ok(review);
});

app.Run();
