using PolicyCopilot.Domain.Enums;

namespace PolicyCopilot.Domain.Models;

public sealed record GroundedAnswer(
    Guid QuestionId,
    string Answer,
    IReadOnlyList<Citation> Citations,
    string Confidence,
    bool SufficientEvidence,
    IReadOnlyList<string> MissingInformation,
    string ModelName,
    string ModelVersion,
    string PromptVersion,
    int InputTokens,
    int OutputTokens,
    decimal EstimatedCost,
    long RetrievalLatencyMilliseconds,
    long ModelLatencyMilliseconds,
    long TotalLatencyMilliseconds)
{
    public string ProviderName { get; init; } = "Unspecified";
    public TokenUsageKind TokenUsageKind { get; init; } = TokenUsageKind.Estimated;
}
