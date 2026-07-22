namespace PolicyCopilot.Domain.Models;

public sealed record PolicyChunk(
    string Id,
    Guid PolicyDocumentId,
    string DocumentTitle,
    string Content,
    string Section,
    int PageNumber,
    int ChunkIndex,
    DateOnly? EffectiveDate,
    DateOnly? ExpirationDate,
    string Jurisdiction,
    string PlanType);
