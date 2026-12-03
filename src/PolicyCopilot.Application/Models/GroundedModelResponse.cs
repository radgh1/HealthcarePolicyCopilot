using PolicyCopilot.Domain.Enums;

namespace PolicyCopilot.Application.Models;

public sealed record GroundedModelResponse(
    string Answer,
    bool SufficientEvidence,
    string Confidence,
    IReadOnlyList<string> MissingInformation,
    IReadOnlyList<string> CitationChunkIds,
    string ModelName,
    string ModelVersion,
    string PromptVersion,
    int InputTokens,
    int OutputTokens)
{
    public string ProviderName { get; init; } = "Unspecified";
    public TokenUsageKind TokenUsageKind { get; init; } = TokenUsageKind.Estimated;
}
