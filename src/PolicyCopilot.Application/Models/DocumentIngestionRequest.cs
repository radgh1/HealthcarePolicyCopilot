namespace PolicyCopilot.Application.Models;

public sealed record DocumentIngestionRequest(string FileName, string ContentType, string Title, string Jurisdiction,
    string PlanType, DateOnly? EffectiveDate, DateOnly? ExpirationDate, Stream Content, long Length,
    string ActorId, string CorrelationId, bool IsSyntheticData = false);

public sealed record DocumentIngestionResult(Guid DocumentId, string Status, int ChunkCount, string CorrelationId);
