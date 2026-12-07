using System.Collections.Concurrent;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Exceptions;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class InMemoryHumanReviewService : IHumanReviewService, IReviewRecordPersistenceInfo
{
    public string PersistenceDescription => "process-local in-memory; not durable across restarts";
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
            ReviewerRole = null,
            ReviewerComments = null
        };

        return Task.FromResult(_recommendations[recommendation.Id]);
    }

    public Task<AuthorizationRecommendation> UpdatePendingReviewAsync(Guid recommendationId,
        AuthorizationRecommendation replacement, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        if (replacement.Id != recommendationId)
            throw new ArgumentException("The replacement must retain the pending review identity.", nameof(replacement));
        while (_recommendations.TryGetValue(recommendationId, out var current))
        {
            EnsurePending(current);
            var updated = replacement with
            {
                Id = current.Id,
                QuestionId = current.QuestionId,
                CreatedAt = current.CreatedAt,
                ReviewStatus = ReviewStatus.Pending,
                ReviewedAt = null,
                ReviewerId = null,
                ReviewerRole = null,
                ReviewerComments = null
            };
            if (_recommendations.TryUpdate(recommendationId, updated, current))
                return Task.FromResult(updated);
        }
        throw new KeyNotFoundException($"Review recommendation '{recommendationId}' was not found.");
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
        string? comments,
        string? correlationId,
        CancellationToken cancellationToken)
    {
        ValidateReviewer(reviewerId, reviewerRole);
        var recommendation = await GetRequiredAsync(recommendationId);
        EnsurePending(recommendation);
        var updated = recommendation with
        {
            ReviewStatus = ReviewStatus.Approved,
            ReviewedAt = _clock.UtcNow,
            ReviewerId = reviewerId,
            ReviewerRole = reviewerRole,
            ReviewerComments = comments
        };

        _recommendations[recommendationId] = updated;

        await _auditService.RecordAsync(
            new AuditEntry(
                Guid.NewGuid(),
                string.IsNullOrWhiteSpace(correlationId) ? Guid.NewGuid().ToString("N") : correlationId,
                "RecommendationApproved",
                "AuthorizationRecommendation",
                recommendationId.ToString(),
                reviewerId,
                reviewerRole,
                _clock.UtcNow,
                $"Recommendation {recommendationId} approved."),
            cancellationToken);

        return updated;
    }

    public async Task<AuthorizationRecommendation> RejectAsync(
        Guid recommendationId,
        string reviewerId,
        string reviewerRole,
        string? comments,
        string? correlationId,
        CancellationToken cancellationToken)
    {
        ValidateReviewer(reviewerId, reviewerRole);
        var recommendation = await GetRequiredAsync(recommendationId);
        EnsurePending(recommendation);
        var updated = recommendation with
        {
            ReviewStatus = ReviewStatus.Rejected,
            ReviewedAt = _clock.UtcNow,
            ReviewerId = reviewerId,
            ReviewerRole = reviewerRole,
            ReviewerComments = comments
        };

        _recommendations[recommendationId] = updated;

        await _auditService.RecordAsync(
            new AuditEntry(
                Guid.NewGuid(),
                string.IsNullOrWhiteSpace(correlationId) ? Guid.NewGuid().ToString("N") : correlationId,
                "RecommendationRejected",
                "AuthorizationRecommendation",
                recommendationId.ToString(),
                reviewerId,
                reviewerRole,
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

    private static void ValidateReviewer(string reviewerId, string reviewerRole)
    {
        if (string.IsNullOrWhiteSpace(reviewerId)) throw new DomainRuleViolationException("Reviewer ID is required.");
        if (!string.Equals(reviewerRole, "Reviewer", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(reviewerRole, "Administrator", StringComparison.OrdinalIgnoreCase))
            throw new DomainRuleViolationException("Reviewer role must be Reviewer or Administrator; AI services cannot decide reviews.");
    }

    private static void EnsurePending(AuthorizationRecommendation recommendation)
    {
        if (recommendation.ReviewStatus != ReviewStatus.Pending)
            throw new DomainRuleViolationException("An already decided review cannot be decided again.");
    }
}
