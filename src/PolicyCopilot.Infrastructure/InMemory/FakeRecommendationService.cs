using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class FakeRecommendationService : IRecommendationService
{
    public Task<AuthorizationRecommendation> DraftAsync(
        PolicyQuestion question,
        GroundedAnswer answer,
        CancellationToken cancellationToken)
    {
        var recommendation = new AuthorizationRecommendation(
            Guid.NewGuid(),
            question.Id,
            "Draft recommendation generated from grounded policy evidence.",
            answer.SufficientEvidence
                ? "Proceed to human reviewer for final decision."
                : "Insufficient evidence. Collect additional documentation.",
            answer.Citations,
            answer.MissingInformation,
            answer.SufficientEvidence ? [] : ["InsufficientEvidence"],
            Domain.Enums.ReviewStatus.Pending,
            DateTimeOffset.UtcNow,
            null,
            null,
            null);

        return Task.FromResult(recommendation);
    }
}
