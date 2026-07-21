using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.Interfaces;

public interface IRecommendationService
{
    Task<AuthorizationRecommendation> DraftAsync(
        PolicyQuestion question,
        GroundedAnswer answer,
        CancellationToken cancellationToken);
}
