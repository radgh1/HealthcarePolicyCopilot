using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class FakeLanguageModelService : ILanguageModelService
{
    public Task<GroundedModelResponse> GenerateGroundedResponseAsync(
        string question,
        IReadOnlyList<PolicyChunk> chunks,
        CancellationToken cancellationToken)
    {
        if (chunks.Count == 0)
        {
            return Task.FromResult(new GroundedModelResponse(
                "Insufficient policy evidence.",
                false,
                "Low",
                ["No relevant policy passages were retrieved."],
                [],
                "fake-gpt-health-policy",
                "v1",
                "prompt-local-v1",
                150,
                45));
        }

        var combinedAnswer = string.Join(" ", chunks.Take(2).Select(x => x.Content));
        var answer = combinedAnswer.Length > 400
            ? combinedAnswer[..400]
            : combinedAnswer;

        return Task.FromResult(new GroundedModelResponse(
            answer,
            true,
            "Medium",
            [],
            chunks.Select(x => x.Id).Distinct(StringComparer.Ordinal).ToList(),
            "fake-gpt-health-policy",
            "v1",
            "prompt-local-v1",
            280,
            130));
    }
}
