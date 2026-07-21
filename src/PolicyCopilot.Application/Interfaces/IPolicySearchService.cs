using PolicyCopilot.Application.Models;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.Interfaces;

public interface IPolicySearchService
{
    Task<IReadOnlyList<PolicyChunk>> SearchAsync(PolicySearchRequest request, CancellationToken cancellationToken);
}
