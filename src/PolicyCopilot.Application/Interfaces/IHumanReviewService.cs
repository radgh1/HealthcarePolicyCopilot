using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.Interfaces;

public interface IHumanReviewService
{
    Task<AuthorizationRecommendation> CreatePendingReviewAsync(
        AuthorizationRecommendation recommendation,
        string correlationId,
        CancellationToken cancellationToken);

    Task<AuthorizationRecommendation> UpdatePendingReviewAsync(
        Guid recommendationId,
        AuthorizationRecommendation replacement,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<AuthorizationRecommendation>> ListAsync(CancellationToken cancellationToken);

    Task<AuthorizationRecommendation?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<AuthorizationRecommendation> ApproveAsync(
        Guid recommendationId,
        string reviewerId,
        string reviewerRole,
        string? comments,
        string? correlationId,
        CancellationToken cancellationToken);

    Task<AuthorizationRecommendation> RejectAsync(
        Guid recommendationId,
        string reviewerId,
        string reviewerRole,
        string? comments,
        string? correlationId,
        CancellationToken cancellationToken);
}
