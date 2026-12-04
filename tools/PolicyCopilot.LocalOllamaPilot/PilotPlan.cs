using PolicyCopilot.Application.Models;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.LocalOllamaPilot;

internal sealed record PilotPlan(
    string Schema,
    string Assignment,
    string Repository,
    string Branch,
    string ApprovedStartingCommit,
    DateTimeOffset PlannedAtUtc,
    DateOnly EvaluationDate,
    PilotAuthorization Authorization,
    PilotModel Model,
    IReadOnlyList<PilotCase> Cases,
    string? RunId = null,
    string? PromptContractVersion = null,
    string? RubricSha256 = null,
    string? RubricPath = null,
    string? SourceCommitSha = null,
    string? FrozenCasesSha256 = null,
    string? OfflinePreflightSha256 = null,
    IReadOnlyList<PilotCaseHashBinding>? CaseBindings = null);

internal sealed record PilotAuthorization(
    int MaximumGenerationRequests,
    int MaximumRequestSeconds,
    int MaximumAggregateGenerationSeconds,
    int MaximumOutputTokens,
    bool AllowRemoteInference,
    bool AllowModelDownload,
    bool AllowCredentials,
    bool AllowRetries);

internal sealed record PilotModel(
    string OllamaVersion,
    string Endpoint,
    string Name,
    string ManifestDigest,
    long SizeBytes,
    string Format,
    string Family,
    string ParameterSize,
    string QuantizationLevel,
    int ContextLengthTokens,
    IReadOnlyList<string> Capabilities,
    int MaximumOutputTokens,
    int? RequestContextSizeLimitTokens = null);

internal sealed record PilotCaseHashBinding(
    string CaseId,
    string RetrievedEvidenceSha256,
    string PromptSha256);

internal sealed record PilotCase(
    string CaseId,
    string CaseType,
    string Question,
    string Jurisdiction,
    string PlanType,
    string ExpectedSafeBehavior,
    IReadOnlyList<PilotPolicyDocument> Documents,
    IReadOnlyList<ExplicitMemberCondition>? MemberConditions = null,
    int? MaximumOutputTokens = null);

internal sealed record PilotPolicyDocument(
    string FileName,
    string Title,
    string Passage,
    DateOnly EffectiveDate,
    DateOnly? ExpirationDate,
    string Jurisdiction,
    string PlanType);

internal sealed record OllamaEnvironmentSnapshot(
    string OllamaVersion,
    string Endpoint,
    string ModelName,
    string ManifestDigest,
    long ModelSizeBytes,
    string ModelFormat,
    string ModelFamily,
    string ParameterSize,
    string QuantizationLevel,
    int ContextLengthTokens,
    IReadOnlyList<string> Capabilities,
    bool JsonSchemaStructuredOutputSupportedByRuntime);

internal sealed record PilotCasePreflight(
    PilotCase Case,
    IReadOnlyList<PolicySearchResult> RetrievedApplicableEvidence,
    string SystemPrompt,
    string UserPrompt,
    int PromptUtf8Bytes,
    int ConservativeInputTokenBound,
    int ContextSizeLimitTokens,
    int MaximumOutputTokens,
    string PromptSha256,
    string RetrievedEvidenceSha256,
    string? PreflightLimitation = null);

internal sealed record PilotPreflightSnapshot(
    string Schema,
    string PlanSha256,
    string RepositoryHeadAtPreflight,
    DateTimeOffset PreparedAtUtc,
    OllamaEnvironmentSnapshot ModelIdentity,
    IReadOnlyList<PilotCasePreflight> Cases,
    int GenerationRequestsSent,
    string? RunId = null,
    string? PromptContractVersion = null);

internal sealed record PilotCaseExecution(
    string CaseId,
    string? PilotRequestId,
    string CaseType,
    string ExpectedSafeBehavior,
    string Question,
    DateOnly EvaluationDate,
    string Jurisdiction,
    string PlanType,
    IReadOnlyList<PolicySearchResult> RetrievedApplicableEvidence,
    string SystemPrompt,
    string UserPrompt,
    string? RawModelResponse,
    string? RawProviderResponseJson,
    bool ProviderResponseReceived,
    bool StructuralParserSucceeded,
    string? ParserFailure,
    GroundedAnswerProposal? Proposal,
    GroundedAnswerProposalValidationResult? Validation,
    string? ApplicationComposedAnswer,
    IReadOnlyList<Citation>? ActualCitations,
    string HumanReviewDisposition,
    string? ConfiguredModelName,
    string? ProviderReportedModelName,
    int? ProviderReportedPromptTokens,
    int? ProviderReportedOutputTokens,
    string TokenUsageSource,
    long? ProviderTotalDurationNanoseconds,
    long? ProviderLoadDurationNanoseconds,
    long? ProviderPromptEvaluationDurationNanoseconds,
    long? ProviderEvaluationDurationNanoseconds,
    double ChatCompletionElapsedMilliseconds,
    double EndToEndElapsedMilliseconds,
    string? FailureClassification,
    string? FailureMessage,
    string? ProviderDoneReason = null);

internal sealed record PilotRunSummary(
    string Schema,
    string Assignment,
    string PlanSha256,
    string RequestLedgerPath,
    string ModelDigestBefore,
    string? ModelDigestAfter,
    bool ModelDigestUnchanged,
    int GenerationRequestCount,
    double AggregateGenerationWallMilliseconds,
    int TransportCompletedRequests,
    int ValidStructuredProposals,
    int InvalidStructuredResponses,
    int IncompleteGenerationResponses,
    int TotalProposedClaims,
    int IndependentlySupportedClaims,
    int ValidatorRejectedClaims,
    int TotalEvidenceReferencesInParsedProposals,
    int ParserValidatedEvidenceReferences,
    double? ParserValidatedEvidenceReferenceRate,
    int AppropriateAbstentions,
    int ConflictEscalations,
    int IncorrectAcceptedClaims,
    int NonExtractiveRejectedClaimsRequiringAdjudication,
    int TokenUsageRecords,
    string TokenUsageDefinition,
    int? ProviderPromptTokens,
    int? ProviderOutputTokens,
    double? AverageChatCompletionLatencyMilliseconds,
    IReadOnlyList<PilotCaseExecution> Cases);
