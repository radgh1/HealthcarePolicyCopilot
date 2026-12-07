using Microsoft.SemanticKernel.ChatCompletion;

namespace PolicyCopilot.Infrastructure.SemanticKernel;

/// <summary>
/// Marker boundary for the unit-test-only synthetic completion path. It is never registered by the host.
/// </summary>
internal interface IOfflineSyntheticChatCompletionService : IChatCompletionService
{
}

internal sealed record OfflineStructuredAnswerProposalExecution(
    PolicyCopilot.Application.Models.GroundedAnswerProposal Proposal,
    string ExecutionProvider,
    int PromptUtf8Bytes,
    int EstimatedInputTokens,
    int CompletionUtf8Bytes,
    int EstimatedOutputTokens,
    PolicyCopilot.Domain.Enums.TokenUsageKind TokenUsageKind);
