using PolicyCopilot.Application.Models;

namespace PolicyCopilot.Application.Interfaces;

public interface IPolicySearchService
{
    Task<IReadOnlyList<PolicySearchResult>> SearchAsync(PolicySearchRequest request, CancellationToken cancellationToken);
}
