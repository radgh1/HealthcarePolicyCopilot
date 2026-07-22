namespace PolicyCopilot.Api.Contracts;

public sealed record AskQuestionRequest(
    string Question,
    string UserId,
    string? CorrelationId,
    string? Jurisdiction,
    string? PlanType);
