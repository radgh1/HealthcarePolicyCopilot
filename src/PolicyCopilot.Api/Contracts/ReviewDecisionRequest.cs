namespace PolicyCopilot.Api.Contracts;

public sealed record ReviewDecisionRequest(
    string ReviewerId,
    string ReviewerRole,
    string? Comments,
    string? CorrelationId);
