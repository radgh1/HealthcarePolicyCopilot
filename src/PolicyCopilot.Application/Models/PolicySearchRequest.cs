namespace PolicyCopilot.Application.Models;

public sealed record PolicySearchRequest(
    string Question,
    string? Jurisdiction,
    string? PlanType,
    int Top);
