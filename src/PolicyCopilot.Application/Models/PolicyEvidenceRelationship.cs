namespace PolicyCopilot.Application.Models;

public enum PolicyEvidenceRelationshipType
{
    Contradicts,
    Supersedes,
    Modifies,
    Supplements,
    DefinesException,
    RequiresDocumentation
}

public sealed record PolicyEvidenceRelationship(
    string SourceEvidenceId,
    string TargetEvidenceId,
    PolicyEvidenceRelationshipType Type,
    string Jurisdiction,
    string PlanType,
    DateOnly? EffectiveFrom,
    DateOnly? EffectiveThrough,
    IReadOnlyList<string> ApplicabilityConstraints,
    string SourcePassageReference,
    string SourceSupportingText,
    string TargetPassageReference,
    string TargetSupportingText);

public sealed record PolicyEvidenceRelationshipSelection(
    IReadOnlyList<PolicySearchResult> SelectedEvidence,
    IReadOnlyList<PolicyEvidenceRelationship> Relationships,
    string Answer,
    IReadOnlyList<string> MissingInformation,
    bool SufficientEvidence);
