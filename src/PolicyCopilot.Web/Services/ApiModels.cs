using System.Text.Json;

namespace PolicyCopilot.Web.Services;

public sealed record ApiResult<T>(T? Value, string? Error, bool IsSuccess)
{
    public static ApiResult<T> Success(T value) => new(value, null, true);
    public static ApiResult<T> Failure(string error) => new(default, error, false);
}
public sealed record DocumentItem(Guid Id, string FileName, string Title, string Jurisdiction, string PlanType, string Status,
    int ChunkCount, DateOnly? EffectiveDate, DateOnly? ExpirationDate, DateTimeOffset UploadedAt);
public sealed record UploadResult(Guid DocumentId, string Status, int ChunkCount, string CorrelationId);
public sealed record AskRequest(string Question, string UserId, string? CorrelationId, string Jurisdiction, string PlanType);
public sealed record CitationItem(Guid PolicyDocumentId, string DocumentTitle, string Section, int PageNumber, string ChunkId, int ChunkIndex, string QuotedText);
public sealed record ModelInfo(string Name, string Version, string PromptVersion);
public sealed record UsageInfo(int InputTokens, int OutputTokens, decimal EstimatedCost);
public sealed record LatencyInfo(long RetrievalMilliseconds, long ModelMilliseconds, long TotalMilliseconds);
public sealed record QuestionResponse(Guid QuestionId, string Answer, bool SufficientEvidence, string Confidence,
    CitationItem[] Citations, string[] MissingInformation, Guid? ReviewId, ModelInfo Model, UsageInfo Usage, LatencyInfo Latency, string CorrelationId);
public sealed record ReviewItem(Guid Id, Guid QuestionId, string Summary, string Recommendation, CitationItem[] SupportingCitations,
    string[] MissingInformation, string[] RiskFlags, int ReviewStatus, DateTimeOffset CreatedAt, DateTimeOffset? ReviewedAt,
    string? ReviewerId, string? ReviewerRole, string? ReviewerComments);
public sealed record ReviewDecision(string ReviewerId, string ReviewerRole, string? Comments, string? CorrelationId);
public sealed record DashboardSummary(int TotalDocuments, int TotalChunks, int TotalQuestions, int PendingReviews, int ApprovedReviews,
    int RejectedReviews, double AverageTotalLatency, decimal EstimatedTotalCost, JsonElement[] RecentQuestions,
    JsonElement[] RecentDocuments, ReviewItem[] PendingReviewItems, JsonElement Providers);
public sealed record TraceSummary(Guid QuestionId, string Question, string CorrelationId, DateTimeOffset Timestamp,
    bool SufficientEvidence, int RetrievalResultCount, string Model, long TotalLatency, decimal EstimatedCost, string ReviewStatus);
public sealed record EvaluationSummary(int TotalCases, int PassedCases, double PassRate, double SufficientEvidenceAccuracy,
    double CitationAccuracy, double RetrievalHitRate, double AverageLatency, decimal AverageEstimatedCost);
public sealed record EvaluationEnvelope(JsonElement[] Cases, EvaluationSummary Summary);
public sealed record SystemStatus(string Version, string Environment, string ApiHealth, string AiProvider, string SearchProvider,
    string StorageProvider, string MessagingProvider, string EventProvider, string TraceProvider, DateTimeOffset ApplicationStartedAt,
    DateTimeOffset CurrentUtcTime, int DocumentCount, int QuestionCount, int PendingReviewCount);
