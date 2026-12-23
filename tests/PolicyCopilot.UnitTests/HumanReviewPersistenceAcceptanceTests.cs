using System.IO;
using FluentAssertions;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Exceptions;
using PolicyCopilot.Domain.Models;
using PolicyCopilot.Infrastructure.InMemory;

namespace PolicyCopilot.UnitTests;

/// <summary>
/// Trusted acceptance contract for the first durable human-review implementation.
///
/// The current public review-service constructor has no persistence-location argument.
/// The isolated root is therefore a test-owned boundary marker, not a new production API:
/// a future implementation must connect its supported configuration/DI path to this same
/// root without changing this acceptance contract.
/// </summary>
public sealed class HumanReviewPersistenceAcceptanceTests
{
    private static readonly DateTimeOffset CreatedAt =
        new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset ReviewTime =
        new(2026, 12, 21, 12, 5, 0, TimeSpan.Zero);

    [Fact]
    public async Task PendingReview_SurvivesServiceReconstruction_WithStableIdentity()
    {
        var root = NewIsolatedPersistenceRoot();
        var original = Recommendation();

        var first = NewService(root, new InMemoryAuditService());
        await first.CreatePendingReviewAsync(original, "c249a-pending", default);

        var reconstructed = NewService(root, new InMemoryAuditService());
        var recovered = await reconstructed.GetByIdAsync(original.Id, default);

        recovered.Should().NotBeNull("a pending review must survive service reconstruction");
        recovered!.Id.Should().Be(original.Id);
        recovered.QuestionId.Should().Be(original.QuestionId);
        recovered.CreatedAt.Should().Be(original.CreatedAt);
    }

    [Fact]
    public async Task PendingReview_SurvivesServiceReconstruction_WithEvidenceAndCitations()
    {
        var root = NewIsolatedPersistenceRoot();
        var original = Recommendation();

        var first = NewService(root, new InMemoryAuditService());
        await first.CreatePendingReviewAsync(original, "c249a-evidence", default);

        var reconstructed = NewService(root, new InMemoryAuditService());
        var recovered = await reconstructed.GetByIdAsync(original.Id, default);

        recovered.Should().NotBeNull("the review evidence is part of the persisted record");
        recovered!.SupportingCitations.Should().Equal(original.SupportingCitations);
        recovered.MissingInformation.Should().Equal(original.MissingInformation);
        recovered.RiskFlags.Should().Equal(original.RiskFlags);
        recovered.Summary.Should().Be(original.Summary);
        recovered.Recommendation.Should().Be(original.Recommendation);
    }

    [Fact]
    public async Task PendingReview_RemainsPendingAndIsNotImplicitlyApprovedAfterReconstruction()
    {
        var root = NewIsolatedPersistenceRoot();
        var original = Recommendation();

        var first = NewService(root, new InMemoryAuditService());
        await first.CreatePendingReviewAsync(original, "c249a-pending-state", default);

        var reconstructed = NewService(root, new InMemoryAuditService());
        var recovered = await reconstructed.GetByIdAsync(original.Id, default);

        recovered.Should().NotBeNull("reconstruction must not lose or synthesize a decision");
        recovered!.ReviewStatus.Should().Be(ReviewStatus.Pending);
        recovered.ReviewedAt.Should().BeNull();
        recovered.ReviewerId.Should().BeNull();
        recovered.ReviewerRole.Should().BeNull();
        recovered.ReviewerComments.Should().BeNull();
    }

    [Fact]
    public async Task DuplicateReviewSubmission_DoesNotReplaceTheOriginalRecordOrCreateAnotherRecord()
    {
        var root = NewIsolatedPersistenceRoot();
        var original = Recommendation();
        var replacementEvidence = Citation("replacement-chunk", "Replacement text must not overwrite the original review.");
        var duplicate = original with
        {
            Summary = "Synthetic duplicate submission",
            SupportingCitations = [replacementEvidence],
            Recommendation = "DRAFT ONLY — replacement data must not replace the original record."
        };

        var service = NewService(root, new InMemoryAuditService());
        await service.CreatePendingReviewAsync(original, "c249a-original", default);

        try
        {
            await service.CreatePendingReviewAsync(duplicate, "c249a-duplicate", default);
        }
        catch (Exception exception) when (exception is ArgumentException or DomainRuleViolationException or InvalidOperationException)
        {
            // Rejection is an acceptable duplicate-prevention behavior. The original record
            // must still be the only actionable record after the rejected attempt.
        }

        var records = await service.ListAsync(default);
        records.Should().ContainSingle();
        records[0].Id.Should().Be(original.Id);
        records[0].SupportingCitations.Should().Equal(original.SupportingCitations);
        records[0].Summary.Should().Be(original.Summary);
        records[0].ReviewStatus.Should().Be(ReviewStatus.Pending);
    }

    [Fact]
    public async Task ApprovedDecision_SurvivesServiceReconstruction_WithReviewerFieldsPreserved()
    {
        var root = NewIsolatedPersistenceRoot();
        var audit = new InMemoryAuditService();
        var service = NewService(root, audit);
        var pending = await service.CreatePendingReviewAsync(Recommendation(), "c249a-approve", default);

        var approved = await service.ApproveAsync(
            pending.Id, "reviewer-c249a", "Reviewer", "Approved by a synthetic reviewer.",
            "c249a-approval", default);

        approved.ReviewStatus.Should().Be(ReviewStatus.Approved);
        approved.ReviewerId.Should().Be("reviewer-c249a");
        approved.ReviewerRole.Should().Be("Reviewer");
        approved.ReviewerComments.Should().Be("Approved by a synthetic reviewer.");
        approved.ReviewedAt.Should().Be(ReviewTime);

        var reconstructed = NewService(root, new InMemoryAuditService());
        var recovered = await reconstructed.GetByIdAsync(pending.Id, default);

        recovered.Should().NotBeNull("the terminal decision must survive reconstruction");
        recovered!.ReviewStatus.Should().Be(ReviewStatus.Approved);
        recovered.ReviewerId.Should().Be(approved.ReviewerId);
        recovered.ReviewerRole.Should().Be(approved.ReviewerRole);
        recovered.ReviewerComments.Should().Be(approved.ReviewerComments);
        recovered.ReviewedAt.Should().Be(approved.ReviewedAt);
    }

    [Fact]
    public async Task ExistingReviewGovernance_RemainsRoleBoundAuditedAndImmutable()
    {
        var root = NewIsolatedPersistenceRoot();
        var audit = new InMemoryAuditService();
        var service = NewService(root, audit);
        var pending = await service.CreatePendingReviewAsync(Recommendation(), "c249a-governance", default);

        var invalidRole = () => service.ApproveAsync(
            pending.Id, "model-service", "AI", null, "c249a-invalid-role", default);
        await invalidRole.Should().ThrowAsync<DomainRuleViolationException>();
        (await service.GetByIdAsync(pending.Id, default))!.ReviewStatus.Should().Be(ReviewStatus.Pending);

        var approved = await service.ApproveAsync(
            pending.Id, "reviewer-c249a", "Reviewer", "Approved after review.",
            "c249a-audit", default);

        var secondDecision = () => service.RejectAsync(
            pending.Id, "administrator-c249a", "Administrator", "Must remain immutable.",
            "c249a-second-decision", default);
        await secondDecision.Should().ThrowAsync<DomainRuleViolationException>();

        var entries = await audit.ListAsync(default);
        entries.Should().ContainSingle(entry =>
            entry.Action == "RecommendationApproved" &&
            entry.EntityId == pending.Id.ToString() &&
            entry.CorrelationId == "c249a-audit" &&
            entry.ActorId == approved.ReviewerId &&
            entry.ActorRole == approved.ReviewerRole);
    }

    [Fact]
    public async Task AuditPersistenceFailure_DoesNotLeaveAnApprovedReviewInMemory()
    {
        var root = NewIsolatedPersistenceRoot();
        var service = NewService(root, new ThrowingAuditService());
        var pending = await service.CreatePendingReviewAsync(Recommendation(), "c249a-failure", default);

        var approval = () => service.ApproveAsync(
            pending.Id, "reviewer-c249a", "Reviewer", "This write must fail closed.",
            "c249a-failure-approval", default);
        await approval.Should().ThrowAsync<IOException>();

        var afterFailure = await service.GetByIdAsync(pending.Id, default);
        afterFailure.Should().NotBeNull("a failed persistence operation must not discard the pending record");
        afterFailure!.ReviewStatus.Should().Be(ReviewStatus.Pending);
        afterFailure.ReviewedAt.Should().BeNull();
        afterFailure.ReviewerId.Should().BeNull();
        afterFailure.ReviewerRole.Should().BeNull();
    }

    [Fact]
    public void PersistenceMetadata_MustNotClaimProcessLocalStorageAfterQualification()
    {
        var service = NewService(NewIsolatedPersistenceRoot(), new InMemoryAuditService());
        var persistence = (IReviewRecordPersistenceInfo)service;

        persistence.PersistenceDescription.ToUpperInvariant().Should().NotContain("PROCESS-LOCAL");
        persistence.PersistenceDescription.ToUpperInvariant().Should().NotContain("IN-MEMORY");
    }

    private static IHumanReviewService NewService(string persistenceRoot, IAuditService audit) =>
        new InMemoryHumanReviewService(audit, new FixedClock(ReviewTime));

    private static AuthorizationRecommendation Recommendation() => new(
        Guid.Parse("249a0000-0000-4000-8000-000000000001"),
        Guid.Parse("249a0000-0000-4000-8000-000000000002"),
        "Synthetic pending review",
        "DRAFT ONLY — a qualified human reviewer must make the final determination.",
        [Citation("synthetic-chunk-1", "Synthetic evidence sentence.")],
        ["Synthetic missing information"],
        ["Synthetic risk flag"],
        ReviewStatus.Pending,
        CreatedAt,
        null,
        null,
        null,
        null);

    private static Citation Citation(string chunkId, string quotedText) => new(
        Guid.Parse("249a0000-0000-4000-8000-000000000003"),
        "Synthetic Policy",
        "Coverage",
        1,
        chunkId,
        0,
        quotedText);

    private static string NewIsolatedPersistenceRoot()
    {
        var repositoryRoot = FindRepositoryRoot();
        var path = Path.Combine(repositoryRoot, ".tmp", "c249a-human-review", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "HealthcarePolicyCopilot.sln")))
                return directory.FullName;
        }

        throw new DirectoryNotFoundException("The HCP repository root could not be found from the test base directory.");
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }

    private sealed class ThrowingAuditService : IAuditService
    {
        public Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken) =>
            Task.FromException(new IOException("Synthetic audit persistence failure."));

        public Task<IReadOnlyList<AuditEntry>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AuditEntry>>([]);
    }
}
