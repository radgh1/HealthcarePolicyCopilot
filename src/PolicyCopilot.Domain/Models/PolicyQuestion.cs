namespace PolicyCopilot.Domain.Models;

public sealed record PolicyQuestion(
    Guid Id,
    string Question,
    DateTimeOffset SubmittedAt,
    string UserId,
    string CorrelationId);
