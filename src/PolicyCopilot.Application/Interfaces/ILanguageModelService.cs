using PolicyCopilot.Application.Models;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.Interfaces;

public interface ILanguageModelService
{
    Task<GroundedModelResponse> GenerateGroundedResponseAsync(
        string question,
        IReadOnlyList<PolicyChunk> chunks,
        CancellationToken cancellationToken);
}
