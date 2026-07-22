namespace PolicyCopilot.Domain.Models;

public sealed record AuditEntry(
    Guid Id,
    string CorrelationId,
    string Action,
    string EntityType,
    string EntityId,
    string ActorId,
    string ActorRole,
    DateTimeOffset OccurredAt,
    string Details);
