namespace PolicyCopilot.Domain.Models;

public sealed record AuditEntry(
    Guid Id,
    string CorrelationId,
    string Action,
    string ActorId,
    DateTimeOffset OccurredAt,
    string Details);
