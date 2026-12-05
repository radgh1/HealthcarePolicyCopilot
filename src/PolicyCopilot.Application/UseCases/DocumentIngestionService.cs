using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.UseCases;

public sealed class DocumentIngestionService
{
    private readonly IPolicyDocumentRepository _documents;
    private readonly IPolicyChunkRepository _chunks;
    private readonly IDocumentStorage _storage;
    private readonly IDocumentTextExtractor _extractor;
    private readonly IDocumentChunker _chunker;
    private readonly IAuditService _audit;
    private readonly IClock _clock;
    private readonly LocalRagOptions _options;

    public DocumentIngestionService(IPolicyDocumentRepository documents, IPolicyChunkRepository chunks, IDocumentStorage storage,
        IDocumentTextExtractor extractor, IDocumentChunker chunker, IAuditService audit, IClock clock, LocalRagOptions options)
    { _documents = documents; _chunks = chunks; _storage = storage; _extractor = extractor; _chunker = chunker; _audit = audit; _clock = clock; _options = options; }

    public async Task<DocumentIngestionResult> IngestAsync(DocumentIngestionRequest request, CancellationToken cancellationToken)
    {
        if (!string.Equals(Path.GetExtension(request.FileName), ".txt", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(request.ContentType, "text/plain", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Only .txt files with the text/plain content type are supported.");
        if (request.Length <= 0) throw new ArgumentException("The uploaded file must not be empty.");
        if (request.Length > _options.MaximumFileSizeBytes) throw new ArgumentException($"The uploaded file exceeds the {_options.MaximumFileSizeBytes} byte limit.");

        await using var copy = new MemoryStream();
        await request.Content.CopyToAsync(copy, cancellationToken);
        copy.Position = 0;
        var text = await _extractor.ExtractTextAsync(copy, request.ContentType, cancellationToken);
        text = Regex.Replace(text.Replace("\r\n", "\n", StringComparison.Ordinal), "[ \\t]+", " ").Trim();
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("The uploaded file must contain text.");
        copy.Position = 0;
        var uri = await _storage.UploadAsync(request.FileName, request.ContentType, copy, cancellationToken);
        var documentId = CreateDocumentId(text, request);
        var document = new PolicyDocument(documentId, request.FileName, request.Title.Trim(), request.ContentType, _clock.UtcNow,
            request.EffectiveDate, request.ExpirationDate, PolicyDocumentStatus.Active, uri, request.Jurisdiction, request.PlanType)
        {
            IsSyntheticData = request.IsSyntheticData
        };
        await _documents.AddAsync(document, cancellationToken);
        var chunks = _chunker.Chunk(document.Id, document.Title, text, document.Jurisdiction, document.PlanType,
            document.EffectiveDate, document.ExpirationDate)
            .Select(chunk => chunk with { IsSyntheticData = request.IsSyntheticData })
            .ToArray();
        if (chunks.Length == 0) throw new InvalidOperationException("No searchable chunks could be created.");
        await _chunks.AddRangeAsync(chunks, cancellationToken);
        await AuditAsync("DocumentUploaded", "PolicyDocument", document.Id.ToString(), request.ActorId, "User",
            $"FileName={document.FileName}; Bytes={request.Length}", request.CorrelationId, cancellationToken);
        await AuditAsync("DocumentChunked", "PolicyDocument", document.Id.ToString(), request.ActorId, "User",
            $"ChunkCount={chunks.Length}", request.CorrelationId, cancellationToken);
        return new(document.Id, document.Status.ToString(), chunks.Length, request.CorrelationId);
    }

    private Task AuditAsync(string action, string type, string id, string actor, string role, string details, string correlationId, CancellationToken ct) =>
        _audit.RecordAsync(new AuditEntry(Guid.NewGuid(), correlationId, action, type, id, actor, role, _clock.UtcNow, details), ct);

    private static Guid CreateDocumentId(string normalizedText, DocumentIngestionRequest request)
    {
        var identity = string.Join('\n', normalizedText, request.Title.Trim(), request.Jurisdiction.Trim(),
            request.PlanType.Trim(), request.EffectiveDate?.ToString("O") ?? string.Empty,
            request.ExpirationDate?.ToString("O") ?? string.Empty);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(identity));
        return new Guid(hash.AsSpan(0, 16));
    }
}
