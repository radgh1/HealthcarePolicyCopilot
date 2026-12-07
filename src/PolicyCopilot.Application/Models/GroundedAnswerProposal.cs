namespace PolicyCopilot.Application.Models;

/// <summary>
/// A provider-independent, untrusted proposal. It is not an accepted grounded answer.
/// </summary>
public sealed record GroundedAnswerProposal(
    string SchemaVersion,
    string Disposition,
    string ProposedAnswer,
    IReadOnlyList<GroundedAnswerClaimProposal> Claims,
    IReadOnlyList<string> MissingInformation,
    IReadOnlyList<GroundedConflictObservation> ConflictObservations);

public sealed record GroundedAnswerClaimProposal(
    string ClaimId,
    string Text,
    IReadOnlyList<GroundedAnswerEvidenceReference> EvidenceReferences,
    IReadOnlyList<string> ApplicablePolicyConditions,
    IReadOnlyList<string>? ExcludedSupersededPassages = null);

public sealed record GroundedAnswerEvidenceReference(
    string ChunkId,
    string SupportingQuotation);

public sealed record GroundedConflictObservation(
    string ObservationId,
    string Classification,
    IReadOnlyList<string> EvidenceChunkIds,
    string Summary);
