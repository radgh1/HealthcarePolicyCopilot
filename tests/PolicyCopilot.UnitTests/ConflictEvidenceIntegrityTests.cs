using Microsoft.Extensions.Options;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.UseCases;
using PolicyCopilot.Application.Validation;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Models;
using PolicyCopilot.Infrastructure.InMemory;

namespace PolicyCopilot.UnitTests;

public sealed class ConflictEvidenceIntegrityTests
{
    private static readonly DateTimeOffset EvaluationClock =
        new(2026, 1, 15, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task FilteredConflictIndexesCiteTheEvidenceUsedInTheExplanation()
    {
        var hits = new[]
        {
            Hit("irrelevant", "Unrelated Policy", "Routine claims require a signed form.", 0.8),
            Hit("policy-a", "Policy A", "A member may be covered for a routine outpatient procedure when recovery is stable.", 7.0),
            Hit("policy-b", "Policy B", "A member must not be covered for a routine outpatient procedure when recovery is stable.", 6.0)
        };
        var model = new DeterministicGroundedLanguageModelService(
            Options.Create(new LocalRagOptions { MinimumRelevanceScore = 2.0 }));

        var response = await model.GenerateGroundedResponseAsync("Compare these provisions.", hits, default);

        Assert.Equal(["policy-a", "policy-b"], response.CitationChunkIds);
        var cited = hits.Where(hit => response.CitationChunkIds.Contains(hit.Chunk.Id, StringComparer.Ordinal)).ToArray();
        Assert.Equal(["Policy A", "Policy B"], cited.Select(hit => hit.Chunk.DocumentTitle));
        Assert.Contains("Policy A states:", response.Answer, StringComparison.Ordinal);
        Assert.Contains("Policy B states:", response.Answer, StringComparison.Ordinal);
        Assert.DoesNotContain("Unrelated Policy", response.Answer, StringComparison.Ordinal);
        Assert.All(cited, hit => Assert.Contains(hit.Chunk.DocumentTitle + " states:", response.Answer, StringComparison.Ordinal));
    }

    [Fact]
    public async Task DirectConflictCreatesPendingReviewWithoutDecisionIntent()
    {
        var result = await AskAsync(
        [
            Hit("direct-a", "Policy A", "For members in the fictional Commercial plan, outpatient surgery may be covered when recovery is stable."),
            Hit("direct-b", "Policy B", "For members in the fictional Commercial plan, outpatient surgery must not be covered when recovery is stable.")
        ], "Summarize these provisions.");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.Equal(["Policy A", "Policy B"], result.GroundedAnswer.Citations.Select(citation => citation.DocumentTitle));
        Assert.Contains("These policies conflict.", result.GroundedAnswer.Answer, StringComparison.Ordinal);
        AssertPending(result);
    }

    [Fact]
    public async Task ReferencedSameScopeConflictCreatesPendingReviewWithoutDecisionIntent()
    {
        var result = await AskAsync(
        [
            Hit("referenced-a", "Home Infusion Eligibility Policy A",
                "For the fictional Medicaid plan, homebound status is not required for home infusion. A qualified home-infusion provider must be available."),
            Hit("referenced-b", "Home Infusion Eligibility Policy B",
                "For the same fictional Medicaid plan and home-infusion services covered by Home Infusion Eligibility Policy A, a member is eligible only when the member is homebound and requires skilled home nursing.")
        ], "Compare the policy provisions.");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.Equal(2, result.GroundedAnswer.Citations.Count);
        Assert.Contains("These policies conflict.", result.GroundedAnswer.Answer, StringComparison.Ordinal);
        AssertPending(result);
    }

    [Fact]
    public async Task ReportedConflictWithOnlyOneSupportingSideAbstainsAndCreatesPendingReview()
    {
        var result = await AskAsync(
        [
            Hit("one-sided-a", "Home Infusion Eligibility Policy A",
                "For the fictional Medicaid plan, homebound status is not required for home infusion.")
        ], "These policies conflict; compare their requirements.");

        Assert.False(result.GroundedAnswer.SufficientEvidence);
        Assert.Empty(result.GroundedAnswer.Citations);
        Assert.Equal(DeterministicGroundedLanguageModelService.Refusal, result.GroundedAnswer.Answer);
        Assert.Contains("not substantiated by both active applicable policies", result.GroundedAnswer.MissingInformation.Single(), StringComparison.Ordinal);
        AssertPending(result);
    }

    [Fact]
    public async Task CompatiblePoliciesDoNotCreateConflictReview()
    {
        var result = await AskAsync(
        [
            Hit("compatible-a", "Home Infusion Policy A",
                "For the fictional Commercial plan, home infusion may be covered when the medication is stable for home use."),
            Hit("compatible-b", "Home Infusion Policy B",
                "For the fictional Commercial plan, a qualified in-network provider must deliver home infusion.")
        ], "Summarize these provisions.");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.Equal(2, result.GroundedAnswer.Citations.Count);
        Assert.DoesNotContain("These policies conflict", result.GroundedAnswer.Answer, StringComparison.Ordinal);
        Assert.Null(result.Recommendation);
    }

    [Fact]
    public async Task ExplicitApplicablePrecedenceIsNotTreatedAsUnresolvedConflict()
    {
        var result = await AskAsync(
        [
            Hit("base", "Base Home Infusion Policy",
                "For home infusion, a member may be covered when the medication is stable for home use."),
            Hit("rider", "Supplemental Home Infusion Rider",
                "For home infusion, this Supplemental Home Infusion Rider expressly supersedes the Base Home Infusion Policy. Home infusion may be authorized when a qualified provider is available.")
        ], "Summarize the applicable provisions.");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.Contains("supersedes", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("These policies conflict", result.GroundedAnswer.Answer, StringComparison.Ordinal);
        Assert.Null(result.Recommendation);
    }

    [Fact]
    public async Task ReferencedConflictWithMismatchedPlanScopeIsNotRecognized()
    {
        var result = await AskAsync(
        [
            Hit("scope-a", "Home Infusion Eligibility Policy A",
                "For the fictional Medicaid plan, homebound status is not required for home infusion."),
            Hit("scope-b", "Home Infusion Eligibility Policy B",
                "For the same fictional Medicare plan and home-infusion services covered by Home Infusion Eligibility Policy A, a member is eligible only when the member is homebound and requires skilled home nursing.")
        ], "Summarize the provisions.");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.DoesNotContain("These policies conflict", result.GroundedAnswer.Answer, StringComparison.Ordinal);
        Assert.Null(result.Recommendation);
    }

    [Fact]
    public async Task ReferencedConflictMustPointToTheEvidenceBeingCompared()
    {
        var result = await AskAsync(
        [
            Hit("reference-a", "Home Infusion Eligibility Policy A",
                "For the fictional Medicaid plan, homebound status is not required for home infusion."),
            Hit("reference-b", "Home Infusion Eligibility Policy B",
                "For the same fictional Medicaid plan and home-infusion services covered by Inpatient Rehabilitation Policy C, a member is eligible only when the member is homebound and requires skilled home nursing.")
        ], "Summarize the provisions.");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.DoesNotContain("These policies conflict", result.GroundedAnswer.Answer, StringComparison.Ordinal);
        Assert.Null(result.Recommendation);
    }

    private static async Task<EvaluatePolicyQuestionResult> AskAsync(
        IReadOnlyList<PolicySearchResult> results, string question)
    {
        var options = new LocalRagOptions { MinimumRelevanceScore = 2.0 };
        var audit = new InMemoryAuditService();
        var clock = new FixedClock(EvaluationClock);
        var reviews = new InMemoryHumanReviewService(audit, clock);
        var service = new PolicyQuestionService(
            new EvaluatePolicyQuestionRequestValidator(),
            new FixedSearchService(results),
            new DeterministicGroundedLanguageModelService(Options.Create(options)),
            new FakeRecommendationService(),
            reviews,
            new InMemoryQuestionResultRepository(),
            new FakeUsageCostCalculator(Options.Create(options)),
            audit,
            clock);

        return await service.EvaluateAsync(new(question, "synthetic-test-user", "conflict-regression", "US", "Commercial"), default);
    }

    private static PolicySearchResult Hit(string id, string title, string content, double score = 8.0)
    {
        var chunk = new PolicyChunk(id, Guid.NewGuid(), title, content, "Coverage Criteria", 1, 0,
            new DateOnly(2025, 1, 1), null, "US", "Commercial");
        return new(chunk, score, []);
    }

    private static void AssertPending(EvaluatePolicyQuestionResult result)
    {
        Assert.NotNull(result.Recommendation);
        Assert.Equal(ReviewStatus.Pending, result.Recommendation!.ReviewStatus);
        Assert.Null(result.Recommendation.ReviewerId);
    }

    private sealed class FixedSearchService(IReadOnlyList<PolicySearchResult> results) : IPolicySearchService
    {
        public Task<IReadOnlyList<PolicySearchResult>> SearchAsync(PolicySearchRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(results);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
