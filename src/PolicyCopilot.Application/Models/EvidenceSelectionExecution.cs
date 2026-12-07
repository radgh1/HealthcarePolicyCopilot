using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.Models;

public sealed record EvidenceSelectionCandidate(string EvidenceId, PolicySearchResult Evidence);

public sealed record EvidenceSelectionProviderRequest(
    string ExecutionId,
    string CorrelationId,
    string Question,
    IReadOnlyList<EvidenceSelectionCandidate> Candidates,
    DateOnly EvaluationDate,
    string Jurisdiction,
    string PlanType,
    IReadOnlyList<ExplicitMemberCondition>? MemberConditions);

public sealed record EvidenceSelectionProviderResponse(
    IReadOnlyList<string> SelectedEvidenceIds,
    string ConfiguredProvider,
    string ExecutedProvider,
    string ModelName,
    string? ObservedModelIdentity,
    string ContractVersion,
    string ResponseOrigin,
    int? ProviderReportedInputTokens,
    int? ProviderReportedOutputTokens,
    long ElapsedMilliseconds,
    string? ProviderRequestId = null,
    string? ConfiguredModelIdentity = null,
    string? PlanObservedManifestDigest = null,
    string? CryptographicExecutionBinding = null);

public sealed record EvidenceSelectionPipelineReceipt(
    string ContractVersion,
    string ResponseOrigin,
    IReadOnlyList<string> OriginalSelectedEvidenceIds,
    IReadOnlyList<string> GoverningEvidenceIds,
    IReadOnlyList<string> SupportingEvidenceIds,
    string? ValidationDisposition,
    IReadOnlyList<string> ValidationFindings,
    IReadOnlyList<string> CitationChunkIds,
    string? FailureOrAbstentionReason,
    Guid? ReviewRecordId,
    string? ReviewStatus,
    string ReviewRecordPersistence);

public interface IEvidenceSelectionResponseProvider
{
    string ProviderName { get; }

    Task<EvidenceSelectionProviderResponse> SelectAsync(
        EvidenceSelectionProviderRequest request,
        CancellationToken cancellationToken);
}

public interface IEvidenceSelectionPipelineReceiptWriter
{
    void AttachPipelineResult(EvidenceSelectionProviderResponse response, EvidenceSelectionPipelineReceipt receipt);
}

public sealed class EvidenceSelectionProviderUnavailableException(string message, Exception? innerException = null)
    : Exception(message, innerException);

public sealed record EvidenceSelectionRetrievalTrace(
    string ChunkId,
    Guid PolicyDocumentId,
    string DocumentTitle,
    double Score,
    bool Applicable,
    string? ApplicabilityReason,
    bool SyntheticData);

/// <summary>Safe bounded trace fields for the experimental path; raw provider content is never retained.</summary>
public sealed record EvidenceSelectionApplicationTrace(
    string RetrievalProvider,
    DateOnly EvaluationDate,
    string Jurisdiction,
    string PlanType,
    string ConfiguredProvider,
    string? ExecutedProvider,
    string? ModelName,
    string? ObservedModelIdentity,
    string ContractVersion,
    string ResponseOrigin,
    IReadOnlyList<EvidenceSelectionRetrievalTrace> RetrievalResults,
    IReadOnlyList<string> OriginalSelectedEvidenceIds,
    IReadOnlyList<string> GoverningEvidenceIds,
    IReadOnlyList<string> SupportingEvidenceIds,
    GroundedProposalValidationDisposition? ValidationDisposition,
    IReadOnlyList<GroundedProposalValidationReason> ValidationFindings,
    IReadOnlyList<GroundedEvidenceApplicabilityFinding> ApplicabilityFindings,
    IReadOnlyList<GroundedPolicyPrecedenceFinding> PrecedenceFindings,
    IReadOnlyList<Citation> ActualCitations,
    int? ProviderReportedInputTokens,
    int? ProviderReportedOutputTokens,
    long? ProviderElapsedMilliseconds,
    string? ProviderRequestId,
    string RequestLedgerReceipt,
    bool? ReviewRecordCreated,
    Guid? ReviewRecordId,
    string? ReviewStatus,
    string ReviewRecordPersistence,
    string? FailureOrAbstentionReason,
    string? ConfiguredModelIdentity = null,
    string? PlanObservedManifestDigest = null,
    string? CryptographicExecutionBinding = null);
