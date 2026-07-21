using FluentValidation;
using FluentValidation.Results;
using FluentAssertions;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.UseCases;
using PolicyCopilot.Application.Validation;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Exceptions;
using PolicyCopilot.Domain.Models;
using PolicyCopilot.Infrastructure.InMemory;

namespace PolicyCopilot.UnitTests;

public sealed class PolicyQuestionServiceTests
{
    [Fact]
    public async Task EvaluateAsync_WithRelevantEvidence_ReturnsGroundedAnswerWithCitations()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var service = BuildService(clock, out var documentRepository, out var chunkRepository);

        var docId = Guid.NewGuid();
        await documentRepository.AddAsync(
            new PolicyDocument(
                docId,
                "policy-a.txt",
                "Outpatient Policy A",
                "text/plain",
                clock.UtcNow,
                DateOnly.FromDateTime(clock.UtcNow.UtcDateTime.AddDays(-7)),
                DateOnly.FromDateTime(clock.UtcNow.UtcDateTime.AddDays(30)),
                PolicyDocumentStatus.Active,
                new Uri("https://local.storage/policies/a"),
                "US",
                "Commercial"),
            CancellationToken.None);

        await chunkRepository.AddRangeAsync(
        [
            new PolicyChunk(
                "chunk-1",
                docId,
                "Prior authorization is required for MRI in outpatient settings.",
                "Imaging",
                2,
                0,
                DateOnly.FromDateTime(clock.UtcNow.UtcDateTime.AddDays(-7)),
                DateOnly.FromDateTime(clock.UtcNow.UtcDateTime.AddDays(30)),
                "US",
                "Commercial")
        ],
        CancellationToken.None);

        var result = await service.EvaluateAsync(
            new EvaluatePolicyQuestionRequest(
                "Is prior authorization required for MRI?",
                "user-1",
                "corr-1",
                "US",
                "Commercial"),
            CancellationToken.None);

        result.GroundedAnswer.SufficientEvidence.Should().BeTrue();
        result.GroundedAnswer.Citations.Should().NotBeEmpty();
    }

    [Fact]
    public async Task EvaluateAsync_WithoutEvidence_ReturnsRefusalAnswer()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var service = BuildService(clock, out _, out _);

        var result = await service.EvaluateAsync(
            new EvaluatePolicyQuestionRequest(
                "What is the transplant approval timeline?",
                "user-2",
                "corr-2",
                "US",
                "Commercial"),
            CancellationToken.None);

        result.GroundedAnswer.SufficientEvidence.Should().BeFalse();
        result.GroundedAnswer.Answer.Should().ContainEquivalentOf("sufficient policy evidence");
        result.GroundedAnswer.Citations.Should().BeEmpty();
    }

    [Fact]
    public async Task HumanReview_RequiresHumanReviewer_AndRecordsReviewMetadata()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var audit = new InMemoryAuditService();
        var reviewService = new InMemoryHumanReviewService(audit, clock);

        var pending = await reviewService.CreatePendingReviewAsync(
            new AuthorizationRecommendation(
                Guid.NewGuid(),
                Guid.NewGuid(),
                "summary",
                "recommendation",
                [],
                [],
                [],
                ReviewStatus.Pending,
                clock.UtcNow,
                null,
                null,
                null),
            "corr-3",
            CancellationToken.None);

        Func<Task> aiApproval = async () => await reviewService.ApproveAsync(
            pending.Id,
            "ai-agent",
            "AI",
            "attempted auto-approval",
            "corr-3",
            CancellationToken.None);

        await aiApproval.Should().ThrowAsync<DomainRuleViolationException>();

        clock.AdvanceBy(TimeSpan.FromMinutes(5));

        var approved = await reviewService.ApproveAsync(
            pending.Id,
            "reviewer-1",
            "Reviewer",
            "Approved after manual review",
            "corr-3",
            CancellationToken.None);

        approved.ReviewStatus.Should().Be(ReviewStatus.Approved);
        approved.ReviewerId.Should().Be("reviewer-1");
        approved.ReviewedAt.Should().Be(clock.UtcNow);
    }

    private static PolicyQuestionService BuildService(
        IClock clock,
        out InMemoryPolicyDocumentRepository documentRepository,
        out InMemoryPolicyChunkRepository chunkRepository)
    {
        IValidator<EvaluatePolicyQuestionRequest> validator = new EvaluatePolicyQuestionRequestValidator();
        documentRepository = new InMemoryPolicyDocumentRepository();
        chunkRepository = new InMemoryPolicyChunkRepository();
        var searchService = new FakePolicySearchService(chunkRepository, clock);
        var languageModelService = new FakeLanguageModelService();
        var recommendationService = new FakeRecommendationService();
        var auditService = new InMemoryAuditService();
        var humanReviewService = new InMemoryHumanReviewService(auditService, clock);
        var resultRepository = new InMemoryQuestionResultRepository();
        var costCalculator = new FakeUsageCostCalculator();
        var eventPublisher = new InMemoryEventPublisher();

        return new PolicyQuestionService(
            validator,
            searchService,
            languageModelService,
            documentRepository,
            recommendationService,
            humanReviewService,
            resultRepository,
            costCalculator,
            eventPublisher,
            clock);
    }

    private sealed class FixedClock : IClock
    {
        public FixedClock(DateTimeOffset utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTimeOffset UtcNow { get; private set; }

        public void AdvanceBy(TimeSpan amount)
        {
            UtcNow = UtcNow.Add(amount);
        }
    }
}