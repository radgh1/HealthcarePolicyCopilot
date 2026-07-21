using PolicyCopilot.Domain.Enums;

namespace PolicyCopilot.Domain.Models;

public sealed record PolicyDocument(
    Guid Id,
    string FileName,
    string Title,
    string ContentType,
    DateTimeOffset UploadedAt,
    DateOnly? EffectiveDate,
    DateOnly? ExpirationDate,
    PolicyDocumentStatus Status,
    Uri BlobUri,
    string Jurisdiction,
    string PlanType);
