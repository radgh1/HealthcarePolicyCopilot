using PolicyCopilot.Application.Models;

namespace PolicyCopilot.Application.Interfaces;

public interface ILanguageModelService
{
    Task<GroundedModelResponse> GenerateGroundedResponseAsync(
        string question,
        IReadOnlyList<PolicySearchResult> searchResults,
        CancellationToken cancellationToken);
}
