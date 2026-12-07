using PolicyCopilot.Application.Models;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Api.Contracts;

public sealed record QuestionResponse(Guid QuestionId, string Answer, bool SufficientEvidence, string Confidence,
    IReadOnlyList<Citation> Citations, IReadOnlyList<string> MissingInformation, Guid? ReviewId, ModelResponse Model,
    UsageResponse Usage, LatencyResponse Latency, string CorrelationId)
{
    public static QuestionResponse From(EvaluatePolicyQuestionResult result) => new(result.Question.Id,
        result.GroundedAnswer.Answer, result.GroundedAnswer.SufficientEvidence, result.GroundedAnswer.Confidence,
        result.GroundedAnswer.Citations, result.GroundedAnswer.MissingInformation, result.Recommendation?.Id,
        new ModelResponse(result.GroundedAnswer.ModelName, result.GroundedAnswer.ModelVersion, result.GroundedAnswer.PromptVersion)
        { ProviderName = result.GroundedAnswer.ProviderName },
        new UsageResponse(result.GroundedAnswer.InputTokens, result.GroundedAnswer.OutputTokens, result.GroundedAnswer.EstimatedCost)
        { TokenUsageKind = result.GroundedAnswer.TokenUsageKind.ToString() },
        new(result.GroundedAnswer.RetrievalLatencyMilliseconds, result.GroundedAnswer.ModelLatencyMilliseconds,
            result.GroundedAnswer.TotalLatencyMilliseconds), result.UsageTelemetry.CorrelationId)
    {
        AnswerOrigin = result.EvidenceSelectionTrace is null ? "ConfiguredQuestionService" : "ApplicationComposed",
        EvidenceSelection = result.EvidenceSelectionTrace,
        EvidenceSelectionValidationDisposition = result.EvidenceSelectionTrace?.ValidationDisposition?.ToString()
    };

    public string AnswerOrigin { get; init; } = "ConfiguredQuestionService";
    public EvidenceSelectionApplicationTrace? EvidenceSelection { get; init; }
    public string? EvidenceSelectionValidationDisposition { get; init; }
}
public sealed record ModelResponse(string Name, string Version, string PromptVersion)
{
    public string ProviderName { get; init; } = "Unspecified";
}
public sealed record UsageResponse(int InputTokens, int OutputTokens, decimal EstimatedCost)
{
    public string TokenUsageKind { get; init; } = "Estimated";
}
public sealed record LatencyResponse(long RetrievalMilliseconds, long ModelMilliseconds, long TotalMilliseconds);
