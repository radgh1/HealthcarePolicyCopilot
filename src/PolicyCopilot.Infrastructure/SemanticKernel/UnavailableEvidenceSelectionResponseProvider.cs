using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;

namespace PolicyCopilot.Infrastructure.SemanticKernel;

public sealed class UnavailableEvidenceSelectionResponseProvider : IEvidenceSelectionResponseProvider
{
    public string ProviderName => "Unavailable";

    public Task<EvidenceSelectionProviderResponse> SelectAsync(
        EvidenceSelectionProviderRequest request,
        CancellationToken cancellationToken) =>
        Task.FromException<EvidenceSelectionProviderResponse>(new EvidenceSelectionProviderUnavailableException(
            "No bounded local evidence-selection provider was explicitly configured."));
}
