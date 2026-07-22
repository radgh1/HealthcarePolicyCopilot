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
            "Draft recommendation generated from grounded policy evidence; human review is required.",
            answer.SufficientEvidence
                ? "DRAFT ONLY — submit the cited evidence to an authorized human reviewer for a final decision."
                : "DRAFT ONLY — do not decide; collect additional documentation and obtain human review.",
            answer.Citations,
            answer.MissingInformation,
            answer.SufficientEvidence ? [] : ["InsufficientEvidence"],
            Domain.Enums.ReviewStatus.Pending,
            DateTimeOffset.UtcNow,
            null,
            null,
            null,
            null);

        return Task.FromResult(recommendation);
    }
}
