namespace PolicyCopilot.Application.Models;

public sealed record UsageTelemetry(
    string CorrelationId,
    string TraceId,
    string ModelName,
    string ModelVersion,
    string PromptVersion,
    int InputTokens,
    int OutputTokens,
    decimal EstimatedCost,
    int RetrievedChunkCount,
    long RetrievalLatencyMilliseconds,
    long ModelLatencyMilliseconds,
    long TotalLatencyMilliseconds,
    bool HumanReviewRequired,
    bool SufficientEvidence);
