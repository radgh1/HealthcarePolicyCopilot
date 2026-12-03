using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.Models;

public enum GroundedProposalValidationDisposition
{
    Supported,
    Abstained,
    Contradicted,
    Insufficient,
    Inapplicable,
    UnresolvedConflict,
    InvalidProposal
}

public enum GroundedClaimValidationDisposition
{
    Supported,
    Contradicted,
    Insufficient,
    Inapplicable,
    UnresolvedConflict,
    InvalidProposal
}

public enum GroundedProposalValidationReason
{
    FullPassageExtractiveSupport,
    ClaimReversesNegation,
    ClaimIsNotAnExactFullPassage,
    SupportingQuotationIsNotAuthentic,
    EvidenceIdWasNotSupplied,
    EvidenceIsOutsideRequestedScope,
    EvidenceApplicabilityIsUnknown,
    EvidenceDoesNotMatchQuestionScope,
    ApplicabilityContextIsMissing,
    DuplicateEvidenceIdentifier,
    DuplicateClaimIdentifier,
    MalformedClaim,
    UnsupportedAuxiliaryProposalTextIgnored,
    UnsupportedProposedAnswerIgnored,
    MultipleChunksFromOneDocumentPreventCompleteness,
    RelatedPolicyEvidenceWasOmitted,
    ConditionalMemberFactIsUnknown,
    ConditionalMemberFactDoesNotApply,
    ConditionalMemberFactIsContradictory,
    UnresolvedApplicablePolicyConflict,
    ReportedDisagreementLacksTwoSidedEvidence,
    UnsupportedPolicyPrecedenceClaim,
    UntrustedInstructionLikeEvidenceRejected,
    NoSupportedClaimsWereProposed,
    ApplicationRequiresPendingHumanReview
}

public enum ExplicitMemberConditionStatus
{
    Enrolled,
    NotEnrolled
}

public enum GroundedEvidenceApplicability
{
    Applicable,
    Inapplicable,
    Unknown
}

/// <summary>
/// Explicit application context for independent validation. This is not populated from model output.
/// </summary>
public sealed record GroundedAnswerValidationContext(
    string Question,
    DateOnly EvaluationDate,
    string Jurisdiction,
    string PlanType,
    IReadOnlyList<PolicySearchResult> Evidence,
    IReadOnlyList<ExplicitMemberCondition>? MemberConditions = null);

/// <summary>
/// An explicitly supplied member-specific condition. Missing facts remain unknown.
/// </summary>
public sealed record ExplicitMemberCondition(
    string OptionName,
    ExplicitMemberConditionStatus Status);

public sealed record GroundedClaimValidationResult(
    string ClaimId,
    GroundedClaimValidationDisposition Disposition,
    IReadOnlyList<string> SupportingEvidenceChunkIds,
    IReadOnlyList<GroundedProposalValidationReason> Reasons);

public sealed record GroundedProposalConflictFinding(
    string Classification,
    string FirstEvidenceChunkId,
    string SecondEvidenceChunkId,
    string FirstSupportingText,
    string SecondSupportingText);

public sealed record GroundedEvidenceApplicabilityFinding(
    string EvidenceChunkId,
    GroundedEvidenceApplicability Applicability,
    GroundedProposalValidationReason? Reason);

public sealed record GroundedPolicyPrecedenceFinding(
    string SupersedingEvidenceChunkId,
    string SupersededEvidenceChunkId,
    string SupersedingPassage,
    string SupersededPassage,
    IReadOnlyList<string> ApplicabilityConditions);

public sealed record GroundedAnswerProposalValidationResult(
    GroundedProposalValidationDisposition Disposition,
    IReadOnlyList<GroundedClaimValidationResult> ClaimResults,
    IReadOnlyList<GroundedProposalValidationReason> Reasons,
    IReadOnlyList<string> MissingInformation,
    IReadOnlyList<GroundedProposalConflictFinding> ConflictFindings,
    IReadOnlyList<Citation> Citations,
    string? AcceptedAnswer,
    string ApplicationControlledMessage,
    ReviewStatus ReviewDisposition,
    IReadOnlyList<GroundedEvidenceApplicabilityFinding> ApplicabilityFindings,
    IReadOnlyList<GroundedPolicyPrecedenceFinding> PrecedenceFindings);
