namespace PolicyCopilot.Api.Contracts;

using PolicyCopilot.Application.Models;

public sealed record AskQuestionRequest(
    string Question,
    string UserId,
    string? CorrelationId,
    string? Jurisdiction,
    string? PlanType)
{
    public bool UseExperimentalEvidenceSelection { get; init; }
    public bool AuthorizeExperimentalExecution { get; init; }
    public string? ExperimentalExecutionCaseId { get; init; }
    public IReadOnlyList<ExplicitMemberCondition>? MemberConditions { get; init; }
}
