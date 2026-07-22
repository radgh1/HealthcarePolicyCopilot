namespace PolicyCopilot.Application.Models;

public sealed record EvaluatePolicyQuestionRequest(
    string Question,
    string UserId,
    string? CorrelationId,
    string? Jurisdiction,
    string? PlanType);
