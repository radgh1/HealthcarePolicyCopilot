using PolicyCopilot.Application.Models;

namespace PolicyCopilot.Application.Interfaces;

public interface IEvidenceSelectionExecutionPlan
{
    EvidenceSelectionExecutionAuthorization Authorize(
        bool operatorIntent,
        EvaluatePolicyQuestionRequest request);

    bool IsApprovedSyntheticDocument(
        string title,
        string jurisdiction,
        string planType,
        DateOnly? effectiveDate,
        DateOnly? expirationDate,
        string contentSha256);
}

/// <summary>Provides non-sensitive predicate names for a rejected C191 synthetic document upload.</summary>
public interface IC191SyntheticDocumentAuthorizationDiagnostics
{
    IReadOnlyList<string> GetSyntheticDocumentAuthorizationFailurePredicates(
        string title,
        string jurisdiction,
        string planType,
        DateOnly? effectiveDate,
        DateOnly? expirationDate,
        string contentSha256);
}

public sealed record EvidenceSelectionExecutionAuthorization(
    bool Authorized,
    string? ExecutionCaseId,
    string Reason);
