using System.Text.Json;

namespace PolicyCopilot.Web.Services;

public sealed record ApiResult<T>(T? Value, string? Error, bool IsSuccess)
{
    public static ApiResult<T> Success(T value) => new(value, null, true);
    public static ApiResult<T> Failure(string error) => new(default, error, false);
}
public sealed record DocumentItem(Guid Id, string FileName, string Title, string Jurisdiction, string PlanType, string Status,
    int ChunkCount, DateOnly? EffectiveDate, DateOnly? ExpirationDate, DateTimeOffset UploadedAt, bool IsSyntheticData = false);
public sealed record UploadResult(Guid DocumentId, string Status, int ChunkCount, string CorrelationId);
public sealed record AskRequest(string Question, string UserId, string? CorrelationId, string Jurisdiction, string PlanType)
{
    public bool UseExperimentalEvidenceSelection { get; init; }
    public bool AuthorizeExperimentalExecution { get; init; }
    public string? ExperimentalExecutionCaseId { get; init; }
    public IReadOnlyList<AskMemberCondition> MemberConditions { get; init; } = [];
}
public sealed record AskMemberCondition(string OptionName, int Status);
public sealed record CitationItem(Guid PolicyDocumentId, string DocumentTitle, string Section, int PageNumber, string ChunkId, int ChunkIndex, string QuotedText);
public sealed record ModelInfo(string Name, string Version, string PromptVersion)
{
    public string ProviderName { get; init; } = "Unspecified";
}
public sealed record UsageInfo(int InputTokens, int OutputTokens, decimal EstimatedCost)
{
    public string TokenUsageKind { get; init; } = "Estimated";
}
public sealed record LatencyInfo(long RetrievalMilliseconds, long ModelMilliseconds, long TotalMilliseconds);
public sealed record QuestionResponse(Guid QuestionId, string Answer, bool SufficientEvidence, string Confidence,
    CitationItem[] Citations, string[] MissingInformation, Guid? ReviewId, ModelInfo Model, UsageInfo Usage, LatencyInfo Latency, string CorrelationId)
{
    public string AnswerOrigin { get; init; } = "ConfiguredQuestionService";
    public JsonElement EvidenceSelection { get; init; }
    public string? EvidenceSelectionValidationDisposition { get; init; }
}
public sealed record ReviewItem(Guid Id, Guid QuestionId, string Summary, string Recommendation, CitationItem[] SupportingCitations,
    string[] MissingInformation, string[] RiskFlags, int ReviewStatus, DateTimeOffset CreatedAt, DateTimeOffset? ReviewedAt,
    string? ReviewerId, string? ReviewerRole, string? ReviewerComments);
public sealed record ReviewDecision(string ReviewerId, string ReviewerRole, string? Comments, string? CorrelationId);
public sealed record DashboardSummary(int TotalDocuments, int TotalChunks, int TotalQuestions, int PendingReviews, int ApprovedReviews,
    int RejectedReviews, double AverageTotalLatency, decimal EstimatedTotalCost, JsonElement[] RecentQuestions,
    JsonElement[] RecentDocuments, ReviewItem[] PendingReviewItems, JsonElement Providers);
public sealed record TraceSummary(Guid QuestionId, string Question, string CorrelationId, DateTimeOffset Timestamp,
    bool SufficientEvidence, int RetrievalResultCount, string Model, long TotalLatency, decimal EstimatedCost, string ReviewStatus)
{
    public string AnswerOrigin { get; init; } = "ConfiguredQuestionService";
    public string ExecutionPath { get; init; } = "ConfiguredQuestionService";
    public string? ConfiguredSelectionProvider { get; init; }
    public string? ExecutedSelectionProvider { get; init; }
    public string? RequestLedgerReceipt { get; init; }
    public string? SelectionValidationDisposition { get; init; }
}
public sealed record EvaluationMetric(int Numerator, int Denominator, double? Value);
public sealed record EvaluationMetricSet(EvaluationMetric EvidenceAccuracy, EvaluationMetric CitationCorrectness,
    EvaluationMetric RetrievalHitRate, EvaluationMetric RecallAt5, EvaluationMetric NoAnswerAccuracy,
    EvaluationMetric OverallPassRate);
public sealed record EvaluationSummary(int TotalCases, int PassedCases, double? PassRate,
    double? SufficientEvidenceAccuracy, double? CitationAccuracy, double? RetrievalHitRate,
    double? AverageLatency, decimal? AverageEstimatedCost, int ScoredCases = 0, int UnscoredCases = 0,
    int EmptyRelevanceSetCases = 0, string? CostDescription = null, EvaluationMetricSet? Metrics = null);
public sealed record EvaluationCatalogCase(string Id, string Question, string Category, string Jurisdiction,
    string PlanType, JsonElement ExpectedBehavior, bool Scored, string? Reason, string[] ExpectedCitations,
    bool? ExpectedSufficientEvidence);
public sealed record EvaluationEnvelope(EvaluationCatalogCase[] Cases, EvaluationSummary Summary,
    string? EvaluationClock = null);
public sealed record EvaluationExecutionEnvelope(string EvaluationClock, EvaluationResultCase[] Results,
    EvaluationSummary Summary);
public sealed record EvaluationRetrievedChunk(int Rank, string ChunkId, string DocumentTitle, string Section,
    string Content, double Score, string[] MatchedTerms);
public sealed record EvaluationCitation(string DocumentTitle, string Section, int PageNumber, string ChunkId,
    int ChunkIndex, string QuotedText);
public sealed record EvaluationResultCase(string Id, string Question, bool Scored, string? Reason, bool? Passed,
    string ActualAnswer, string[] ActualCitations, bool SufficientEvidence, string[] RetrievedChunkIds,
    EvaluationRetrievedChunk[] RetrievedChunks, string ReviewStatus, bool HumanReviewRequired,
    double ObservedLatencyMilliseconds, decimal EstimatedInferenceCost, string CostDescription,
    Dictionary<string, EvaluationMetric> Metrics, string[] FailureExplanations, string[] ExpectedCitations,
    EvaluationCitation[] ActualCitationDetails, string[] ModelCitationChunkIds,
    bool ModelClaimedSufficientEvidence, string AnswerDisposition, string? PipelineRejection);
public sealed record SystemStatus(string Version, string Environment, string ApiHealth, string AiProvider, string SearchProvider,
    string StorageProvider, string MessagingProvider, string EventProvider, string TraceProvider, DateTimeOffset ApplicationStartedAt,
    DateTimeOffset CurrentUtcTime, int DocumentCount, int QuestionCount, int PendingReviewCount,
    string ConfiguredAiProvider = "Unknown", string LastExecutionAiProvider = "NotExecuted");
