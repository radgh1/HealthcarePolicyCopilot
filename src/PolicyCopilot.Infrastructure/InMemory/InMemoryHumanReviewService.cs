using System.Collections.Concurrent;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Exceptions;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class InMemoryHumanReviewService : IHumanReviewService
{
    private readonly ConcurrentDictionary<Guid, AuthorizationRecommendation> _recommendations = new();
    private readonly IAuditService _auditService;
    private readonly IClock _clock;

    public InMemoryHumanReviewService(IAuditService auditService, IClock clock)
    {
        _auditService = auditService;
        _clock = clock;
    }

    public Task<AuthorizationRecommendation> CreatePendingReviewAsync(
        AuthorizationRecommendation recommendation,
        string correlationId,
        CancellationToken cancellationToken)
    {
        _recommendations[recommendation.Id] = recommendation with
        {
            ReviewStatus = ReviewStatus.Pending,
            ReviewedAt = null,
            ReviewerId = null,
            ReviewerComments = null
        };

        return Task.FromResult(_recommendations[recommendation.Id]);
    }

    public Task<IReadOnlyList<AuthorizationRecommendation>> ListAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<AuthorizationRecommendation> result = _recommendations.Values
            .OrderByDescending(x => x.CreatedAt)
            .ToList();

        return Task.FromResult(result);
    }

    public Task<AuthorizationRecommendation?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        _recommendations.TryGetValue(id, out var recommendation);
        return Task.FromResult(recommendation);
    }

    public async Task<AuthorizationRecommendation> ApproveAsync(
        Guid recommendationId,
        string reviewerId,
        string reviewerRole,
        string comments,
        string correlationId,
        CancellationToken cancellationToken)
    {
        if (string.Equals(reviewerRole, "AI", StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainRuleViolationException("AI services cannot approve consequential care recommendations.");
        }

        var recommendation = await GetRequiredAsync(recommendationId);
        var updated = recommendation with
        {
            ReviewStatus = ReviewStatus.Approved,
            ReviewedAt = _clock.UtcNow,
            ReviewerId = reviewerId,
            ReviewerComments = comments
        };

        _recommendations[recommendationId] = updated;

        await _auditService.RecordAsync(
            new AuditEntry(
                Guid.NewGuid(),
                correlationId,
                "RecommendationApproved",
                reviewerId,
                _clock.UtcNow,
                $"Recommendation {recommendationId} approved."),
            cancellationToken);

        return updated;
    }

    public async Task<AuthorizationRecommendation> RejectAsync(
        Guid recommendationId,
        string reviewerId,
        string reviewerRole,
        string comments,
        string correlationId,
        CancellationToken cancellationToken)
    {
        if (string.Equals(reviewerRole, "AI", StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainRuleViolationException("AI services cannot reject consequential care recommendations.");
        }

        var recommendation = await GetRequiredAsync(recommendationId);
        var updated = recommendation with
        {
            ReviewStatus = ReviewStatus.Rejected,
            ReviewedAt = _clock.UtcNow,
            ReviewerId = reviewerId,
            ReviewerComments = comments
        };

        _recommendations[recommendationId] = updated;

        await _auditService.RecordAsync(
            new AuditEntry(
                Guid.NewGuid(),
                correlationId,
                "RecommendationRejected",
                reviewerId,
                _clock.UtcNow,
                $"Recommendation {recommendationId} rejected."),
            cancellationToken);

        return updated;
    }

    private Task<AuthorizationRecommendation> GetRequiredAsync(Guid recommendationId)
    {
        if (_recommendations.TryGetValue(recommendationId, out var recommendation))
        {
            return Task.FromResult(recommendation);
        }

        throw new KeyNotFoundException($"Review recommendation '{recommendationId}' was not found.");
    }
}
