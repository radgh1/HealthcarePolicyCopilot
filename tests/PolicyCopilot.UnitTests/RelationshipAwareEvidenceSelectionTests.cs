using Microsoft.Extensions.Options;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.UseCases;
using PolicyCopilot.Application.Validation;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Models;
using PolicyCopilot.Infrastructure.InMemory;

namespace PolicyCopilot.UnitTests;

public sealed class RelationshipAwareEvidenceSelectionTests
{
    private static readonly DateTimeOffset EvaluationClock =
        new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ScopedRiderExplainsOnlyItsSupportedBaseRequirementModification()
    {
        var result = await AskAsync(BaseAdmissionHits(),
            "Compare the base standard and rider rules for urgent inpatient admissions.",
            planType: "Commercial");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.Equal(
            new[] { "North Shore Acute Admission Standard", "North Shore Extended Notice Rider" }.Order(StringComparer.Ordinal),
            result.GroundedAnswer.Citations.Select(citation => citation.DocumentTitle).Order(StringComparer.Ordinal));
        Assert.Contains("24 hours after arrival", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("48 hours after arrival", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("applies only to urgent inpatient admissions", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("members enrolled in the Extended Notice option", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Every other base requirement continues unchanged", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("applies to every member", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Null(result.Recommendation);
    }

    [Fact]
    public async Task UnknownRiderEnrollmentDoesNotProduceAnIndividualEligibilityConclusion()
    {
        var result = await AskAsync(BaseAdmissionHits(),
            "Is this member eligible under the extended notice rider?",
            planType: "Commercial");

        Assert.False(result.GroundedAnswer.SufficientEvidence);
        Assert.Equal(DeterministicGroundedLanguageModelService.Refusal, result.GroundedAnswer.Answer);
        Assert.Contains(result.GroundedAnswer.MissingInformation,
            item => item.Contains("enrollment", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(result.Recommendation);
        Assert.Equal(ReviewStatus.Pending, result.Recommendation!.ReviewStatus);
        Assert.Null(result.Recommendation.ReviewerId);
    }

    [Fact]
    public async Task ExplicitApplicableRiderEnrollmentCanSupportAConditionalExplanationAndStillRequiresReview()
    {
        var result = await AskAsync(BaseAdmissionHits(),
            "The member is currently enrolled in the Extended Notice option. Is this member eligible under the Extended Notice rider?",
            planType: "Commercial");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.Contains("48 hours after arrival", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(result.Recommendation);
        Assert.Equal(ReviewStatus.Pending, result.Recommendation!.ReviewStatus);
        Assert.Null(result.Recommendation.ReviewerId);
    }

    [Fact]
    public async Task ExplicitNonEnrollmentKeepsTheRiderChangeOutOfTheMemberSpecificAnswer()
    {
        var result = await AskAsync(BaseAdmissionHits(),
            "The member is not enrolled in the Extended Notice option. Is this member eligible under the Extended Notice rider?",
            planType: "Commercial");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.Contains("24 hours after arrival", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not enrolled in the Extended Notice option", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("does not apply", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("48 hours after arrival applies", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(result.Recommendation);
        Assert.Equal(ReviewStatus.Pending, result.Recommendation!.ReviewStatus);
    }

    [Theory]
    [InlineData("The member might be enrolled in the Extended Notice option.")]
    [InlineData("If the member were enrolled in the Extended Notice option, the rider deadline might apply.")]
    [InlineData("The member may be enrolled in the Extended Notice option.")]
    public async Task UncertainOrHypotheticalRiderEnrollmentCannotSupportIndividualEligibility(string enrollmentStatement)
    {
        var result = await AskAsync(BaseAdmissionHits(),
            $"{enrollmentStatement} Is this member eligible under the Extended Notice rider?",
            planType: "Commercial");

        Assert.False(result.GroundedAnswer.SufficientEvidence);
        Assert.Equal(DeterministicGroundedLanguageModelService.Refusal, result.GroundedAnswer.Answer);
        Assert.Contains(result.GroundedAnswer.MissingInformation,
            item => item.Contains("enrollment in the Extended Notice option", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(result.Recommendation);
        Assert.Equal(ReviewStatus.Pending, result.Recommendation!.ReviewStatus);
        Assert.Null(result.Recommendation.ReviewerId);
    }

    [Fact]
    public async Task EnrollmentInAnUnrelatedRiderDoesNotEstablishExtendedNoticeApplicability()
    {
        var result = await AskAsync(BaseAdmissionHits(),
            "The member is enrolled in the Dental Services Rider. Is this member eligible under the Extended Notice rider?",
            planType: "Commercial");

        Assert.False(result.GroundedAnswer.SufficientEvidence);
        Assert.Equal(DeterministicGroundedLanguageModelService.Refusal, result.GroundedAnswer.Answer);
        Assert.Contains(result.GroundedAnswer.MissingInformation,
            item => item.Contains("Extended Notice", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(result.Recommendation);
        Assert.Equal(ReviewStatus.Pending, result.Recommendation!.ReviewStatus);
    }

    [Fact]
    public async Task QuestionAskingWhetherTheMemberIsEnrolledDoesNotAssertThatEnrollmentAsFact()
    {
        var result = await AskAsync(BaseAdmissionHits(),
            "Is the member enrolled in the Extended Notice option? If so, is this member eligible under the rider?",
            planType: "Commercial");

        Assert.False(result.GroundedAnswer.SufficientEvidence);
        Assert.Equal(DeterministicGroundedLanguageModelService.Refusal, result.GroundedAnswer.Answer);
        Assert.Contains(result.GroundedAnswer.MissingInformation,
            item => item.Contains("enrollment", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(result.Recommendation);
        Assert.Equal(ReviewStatus.Pending, result.Recommendation!.ReviewStatus);
    }

    [Fact]
    public async Task RiderForAnotherPlanIsNotUsedInAComparison()
    {
        var hits = BaseAdmissionHits(score: 8.0).ToArray();
        hits[1] = hits[1] with { Chunk = hits[1].Chunk with { PlanType = "MedicareAdvantage" } };

        var result = await AskAsync(hits,
            "Compare the base standard and rider rules for urgent inpatient admissions.",
            planType: "Commercial");

        Assert.False(result.GroundedAnswer.SufficientEvidence);
        Assert.DoesNotContain(result.GroundedAnswer.Citations,
            citation => citation.DocumentTitle == "North Shore Extended Notice Rider");
    }

    [Fact]
    public async Task RiderForAnotherJurisdictionIsNotUsedInAComparison()
    {
        var hits = BaseAdmissionHits(score: 8.0).ToArray();
        hits[1] = hits[1] with { Chunk = hits[1].Chunk with { Jurisdiction = "CA" } };

        var result = await AskAsync(hits,
            "Compare the base standard and rider rules for urgent inpatient admissions.",
            jurisdiction: "US",
            planType: "Commercial");

        Assert.False(result.GroundedAnswer.SufficientEvidence);
        Assert.DoesNotContain(result.GroundedAnswer.Citations,
            citation => citation.DocumentTitle == "North Shore Extended Notice Rider");
    }

    [Fact]
    public async Task ExpiredRiderIsNotUsedToOverrideAnActiveBaseRule()
    {
        var hits = BaseAdmissionHits(score: 8.0).ToArray();
        hits[1] = hits[1] with { Chunk = hits[1].Chunk with { ExpirationDate = new DateOnly(2025, 12, 31) } };

        var result = await AskAsync(hits,
            "Compare the base standard and rider rules for urgent inpatient admissions.",
            planType: "Commercial");

        Assert.False(result.GroundedAnswer.SufficientEvidence);
        Assert.DoesNotContain(result.GroundedAnswer.Citations,
            citation => citation.DocumentTitle == "North Shore Extended Notice Rider");
    }

    [Fact]
    public async Task MissingBaseEvidenceDoesNotSupportAComparisonFromTheRiderAlone()
    {
        var result = await AskAsync([BaseAdmissionHits(score: 0.96)[1]],
            "Compare the base standard and rider rules for urgent inpatient admissions.",
            planType: "Commercial");

        Assert.False(result.GroundedAnswer.SufficientEvidence);
        Assert.Empty(result.GroundedAnswer.Citations);
        Assert.Equal(DeterministicGroundedLanguageModelService.Refusal, result.GroundedAnswer.Answer);
        Assert.Contains(result.GroundedAnswer.MissingInformation,
            item => item.Contains("relationship", StringComparison.OrdinalIgnoreCase) ||
                    item.Contains("base", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ComplementaryCriteriaAndExceptionEvidenceAreCombinedConditionally()
    {
        var result = await AskAsync(RehabilitationHits(),
            "Summarize the inpatient step-down rehabilitation criteria and exceptions.",
            planType: "Commercial");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.Equal(
            ["Coastland Neuromobility Step-Down Standard", "Coastland Intensive Therapy Exception and Records"],
            result.GroundedAnswer.Citations.Select(citation => citation.DocumentTitle));
        Assert.Contains("two therapy disciplines", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("three hours daily on five days a week", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("temporary clinical restriction", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("remain excluded", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("is eligible", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Null(result.Recommendation);
    }

    [Fact]
    public async Task RelatedDocumentationRequirementsAreCitedWithTheirCriteria()
    {
        var result = await AskAsync(RehabilitationHits(),
            "What supporting documentation applies to the related inpatient step-down rehabilitation criteria?",
            planType: "Commercial");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.Equal(2, result.GroundedAnswer.Citations.Count);
        Assert.Contains("physician assessment", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("baseline measures", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("individualized care plan", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(
            ["Coastland Neuromobility Step-Down Standard", "Coastland Intensive Therapy Exception and Records"],
            result.GroundedAnswer.Citations.Select(citation => citation.DocumentTitle));
    }

    [Fact]
    public async Task SimilarTitleAndGenericCriteriaTermsDoNotDisplaceTheGroundedPair()
    {
        var hits = RehabilitationHits().ToList();
        hits.Add(Hit("unrelated", "Coastland Inpatient Rehabilitation Criteria Exclusions",
            "Ambulatory imaging claims must be filed within fourteen days after service. The billing record requires the image date and ordering provider.",
            score: 12.0));

        var result = await AskAsync(hits,
            "Summarize the inpatient step-down rehabilitation criteria and exceptions.",
            planType: "Commercial");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.Equal(
            ["Coastland Neuromobility Step-Down Standard", "Coastland Intensive Therapy Exception and Records"],
            result.GroundedAnswer.Citations.Select(citation => citation.DocumentTitle));
        Assert.DoesNotContain(result.GroundedAnswer.Citations,
            citation => citation.DocumentTitle == "Coastland Inpatient Rehabilitation Criteria Exclusions");
        Assert.DoesNotContain("fourteen days", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GenericOutpatientTherapyLanguageDoesNotJoinInpatientCriteriaAndExceptionEvidence()
    {
        var hits = RehabilitationHits().Concat(
        [
            Hit("generic-therapy", "Westhaven Outpatient Therapy Criteria",
                "Outpatient physical therapy may be covered for a functional limitation with measurable functional goals. Therapy visits are scheduled according to the treatment plan. Supporting records must include the evaluation, diagnosis, baseline measures, and progress notes.",
                score: 8.0)
        ]).ToArray();

        var result = await AskAsync(hits,
            "Summarize the inpatient step-down rehabilitation criteria and exceptions.",
            planType: "Commercial");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.Equal(2, result.GroundedAnswer.Citations.Count);
        Assert.DoesNotContain(result.GroundedAnswer.Citations,
            citation => citation.DocumentTitle == "Westhaven Outpatient Therapy Criteria");
        Assert.Equal(2, result.GroundedAnswer.Citations.Select(citation => citation.ChunkId)
            .Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task RelatedDocumentationDoesNotInventPolicyPrecedence()
    {
        var hits = new[]
        {
            Hit("support-base", "Westhaven Respiratory Support Standard",
                "For the fictional Westhaven Commercial plan, a home respiratory support program may be covered when the patient uses prescribed equipment each night.",
                score: 0.96),
            Hit("support-records", "Westhaven Respiratory Support Record Addendum",
                "Under the Westhaven Respiratory Support Standard home equipment program, records must also include an overnight usage log and specialist equipment review.",
                score: 0.95)
        };

        var result = await AskAsync(hits,
            "Compare the respiratory support coverage provision and its supporting documentation.",
            planType: "Commercial");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.Equal(2, result.GroundedAnswer.Citations.Count);
        Assert.Contains("may be covered", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("overnight usage log", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("supersedes", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("overrides", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("governs", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GenuinelyConflictingActivePoliciesStillRequirePendingHumanReview()
    {
        var result = await AskAsync(
        [
            Hit("conflict-a", "Meadow Home Infusion Standard",
                "For members in the fictional Meadow Commercial plan, home infusion may be covered when the medication is stable for home use.",
                score: 8.0),
            Hit("conflict-b", "Meadow Home Infusion Restriction",
                "For members in the fictional Meadow Commercial plan, home infusion must not be covered when the medication is stable for home use.",
                score: 7.0)
        ], "Should we authorize home infusion?", planType: "Commercial");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.Contains("These policies conflict.", result.GroundedAnswer.Answer, StringComparison.Ordinal);
        Assert.Equal(2, result.GroundedAnswer.Citations.Count);
        Assert.NotNull(result.Recommendation);
        Assert.Equal(ReviewStatus.Pending, result.Recommendation!.ReviewStatus);
        Assert.Null(result.Recommendation.ReviewerId);
        Assert.DoesNotContain("approve the request", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("deny the request", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RetrievedConflictOutsideTheQuestionScopeDoesNotReplaceRelevantPolicyEvidence()
    {
        var result = await AskAsync(
        [
            Hit("imaging", "North Coast Advanced Imaging Authorization Rule",
                "For the fictional North Coast Commercial plan, advanced outpatient imaging requires prior plan authorization when the ordering clinician documents persistent symptoms after conservative treatment.",
                score: 8.0),
            Hit("procedure-a", "Silver Bay Ambulatory Procedure Standard A",
                "For the fictional North Coast Commercial plan, routine laparoscopic outpatient procedures may be performed on the same day when recovery is stable.",
                score: 0.9),
            Hit("procedure-b", "Silver Bay Ambulatory Procedure Standard B",
                "For the fictional North Coast Commercial plan, routine laparoscopic outpatient procedures must not be performed on the same day when recovery is stable.",
                score: 0.8)
        ], "Does advanced imaging require prior plan authorization?", planType: "Commercial");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.Equal(["North Coast Advanced Imaging Authorization Rule"],
            result.GroundedAnswer.Citations.Select(citation => citation.DocumentTitle));
        Assert.Contains("advanced outpatient imaging requires prior plan authorization",
            result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("policies conflict", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(result.GroundedAnswer.Citations,
            citation => citation.DocumentTitle.Contains("Ambulatory Procedure", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnsupportedRelationshipBetweenUnrelatedPoliciesRequiresAbstention()
    {
        var result = await AskAsync(
        [
            Hit("implant", "Dental Implant Coverage Rule",
                "Dental implants may be covered after periodontal surgery and bone grafting when healing is complete.", score: 8.0),
            Hit("nutrition", "Medical Nutrition Formula Rule",
                "Medical nutrition formula may be covered for a child with a metabolic condition when a specialist documents need.", score: 7.0)
        ], "Compare the provisions in these two policies.");

        Assert.False(result.GroundedAnswer.SufficientEvidence);
        Assert.Empty(result.GroundedAnswer.Citations);
        Assert.Equal(DeterministicGroundedLanguageModelService.Refusal, result.GroundedAnswer.Answer);
    }

    [Fact]
    public async Task EveryCitationInACombinedAnswerMapsToItsSelectedSupportingEvidence()
    {
        var hits = RehabilitationHits();
        var result = await AskAsync(hits,
            "Summarize the inpatient step-down rehabilitation criteria and exceptions.",
            planType: "Commercial");
        var citedIds = result.GroundedAnswer.Citations.Select(citation => citation.ChunkId).ToArray();
        var citedEvidence = hits.Where(hit => citedIds.Contains(hit.Chunk.Id, StringComparer.Ordinal)).ToArray();

        Assert.Equal(citedIds.Length, citedIds.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(2, citedEvidence.Length);
        Assert.Equal(
            ["Coastland Neuromobility Step-Down Standard", "Coastland Intensive Therapy Exception and Records"],
            citedEvidence.Select(hit => hit.Chunk.DocumentTitle));
        Assert.Contains(citedEvidence, hit =>
            hit.Chunk.DocumentTitle == "Coastland Neuromobility Step-Down Standard" &&
            result.GroundedAnswer.Answer.Contains("three hours daily on five days a week", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(citedEvidence, hit =>
            hit.Chunk.DocumentTitle == "Coastland Intensive Therapy Exception and Records" &&
            result.GroundedAnswer.Answer.Contains("temporary clinical restriction", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("Members without measurable motor goals are not eligible for inpatient neurologic rehabilitation.", "without measurable motor goals are not eligible for inpatient neurologic rehabilitation")]
    [InlineData("Inpatient neurologic rehabilitation without measurable motor goals is not covered.", "without measurable motor goals is not covered")]
    [InlineData("The plan must not authorize inpatient neurologic rehabilitation without measurable motor goals.", "must not authorize inpatient neurologic rehabilitation without measurable motor goals")]
    [InlineData("Inpatient neurologic rehabilitation without measurable motor goals is ineligible for coverage.", "without measurable motor goals is ineligible for coverage")]
    [InlineData("Inpatient neurologic rehabilitation without measurable motor goals does not qualify for coverage.", "without measurable motor goals does not qualify for coverage")]
    [InlineData("Inpatient neurologic rehabilitation without measurable motor goals is excluded from coverage.", "without measurable motor goals is excluded from coverage")]
    public async Task RelatedNegativeEligibilityCoverageAuthorizationAndExclusionFactsAreIncluded(
        string exclusionStatement,
        string requiredFact)
    {
        var result = await AskAsync(NeurologicRehabilitationHits(exclusionStatement),
            "Summarize the inpatient neurologic rehabilitation criteria and exceptions.",
            planType: "Commercial");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.Contains(requiredFact, result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("may be considered", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("is unconditionally eligible",
            result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("is automatically authorized",
            result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, result.GroundedAnswer.Citations.Count);
    }

    [Fact]
    public async Task UnrelatedNegativeStatementIsNotAddedToTheSelectedRehabilitationException()
    {
        var result = await AskAsync(NeurologicRehabilitationHits(
                "Routine dental cleaning is not covered when performed for cosmetic purposes."),
            "Summarize the inpatient neurologic rehabilitation criteria and exceptions.",
            planType: "Commercial");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.Contains("temporary neurologic instability", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("routine dental cleaning", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("cosmetic purposes", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task UnrelatedRetrievedDisagreementDoesNotSuppressASupportedAnswer()
    {
        var result = await AskAsync(
        [
            Hit("silverpine-imaging", "Silverpine Lumbar Imaging Standard",
                "For the fictional Silverpine Commercial plan, an outpatient lumbar MRI may be authorized when symptoms persist after documented conservative treatment.",
                score: 8.0),
            Hit("unrelated-day-surgery", "Cedar Bay Day Surgery Disagreement Notice",
                "The policies disagree about same-day laparoscopic surgery: one permits it for stable recovery, while another requires overnight observation.",
                score: 0.8)
        ], "What authorization requirement applies to Silverpine lumbar MRI after persistent symptoms and conservative treatment?",
            planType: "Commercial");

        Assert.True(result.GroundedAnswer.SufficientEvidence);
        Assert.Equal(["Silverpine Lumbar Imaging Standard"],
            result.GroundedAnswer.Citations.Select(citation => citation.DocumentTitle));
        Assert.Contains("may be authorized", result.GroundedAnswer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(result.Recommendation);
        Assert.Equal(ReviewStatus.Pending, result.Recommendation!.ReviewStatus);
    }

    private static IReadOnlyList<PolicySearchResult> BaseAdmissionHits(double score = 0.96) =>
    [
        Hit("north-shore-base", "North Shore Acute Admission Standard",
            "For urgent inpatient admissions under the fictional North Shore Commercial plan, the member or representative must report the admission within 24 hours after arrival. This base standard remains in force unless a supplemental rider changes a specific reporting requirement.",
            score),
        Hit("north-shore-rider", "North Shore Extended Notice Rider",
            "Scope: This fictional rider applies only to urgent inpatient admissions for members enrolled in the Extended Notice option. For admissions within that scope, this rider changes the base standard's 24-hour reporting deadline to 48 hours after arrival. Every other base requirement continues unchanged.",
            score)
    ];

    private static IReadOnlyList<PolicySearchResult> RehabilitationHits() =>
    [
        Hit("coastland-step-down", "Coastland Neuromobility Step-Down Standard",
            "For the fictional Coastland Commercial plan, intensive step-down rehabilitation may qualify when the patient needs a coordinated program involving at least two therapy disciplines, can participate in three hours daily on five days a week, and has measurable functional goals. The treatment file must record baseline function, projected gains, therapy schedule, and prognosis.",
            0.96),
        Hit("coastland-exception", "Coastland Intensive Therapy Exception and Records",
            "For inpatient step-down rehabilitation, a limited exception applies: A temporary clinical restriction that prevents the full daily therapy target may be considered when the treating specialist records the restriction, expected duration, and an alternative intensive schedule. Services safely available at a lower-intensity setting, or without measurable functional goals, remain excluded. Supporting records must include physician assessment, prior level of function, therapy assessments, baseline measures, individualized care plan, projected gains, schedule, and prognosis.",
            0.95)
    ];

    private static IReadOnlyList<PolicySearchResult> NeurologicRehabilitationHits(string exclusionStatement) =>
    [
        Hit("silverpine-neuro-base", "Silverpine Inpatient Neurologic Rehabilitation Standard",
            "For the fictional Silverpine Commercial plan, inpatient neurologic rehabilitation may be eligible when the member has measurable motor goals and needs coordinated therapy from two disciplines.",
            0.96),
        Hit("silverpine-neuro-exceptions", "Silverpine Neurologic Rehabilitation Exceptions",
            $"Exception: Temporary neurologic instability that interrupts inpatient rehabilitation therapy may be considered when a specialist documents a recovery plan. {exclusionStatement}",
            0.95)
    ];

    private static PolicySearchResult Hit(
        string id,
        string title,
        string content,
        double score = 0.95,
        string jurisdiction = "US",
        string planType = "Commercial",
        DateOnly? effectiveDate = null,
        DateOnly? expirationDate = null)
    {
        var chunk = new PolicyChunk(id, Guid.NewGuid(), title, content, title, 1, 0,
            effectiveDate ?? new DateOnly(2025, 1, 1), expirationDate, jurisdiction, planType);
        return new(chunk, score, []);
    }

    private static async Task<EvaluatePolicyQuestionResult> AskAsync(
        IReadOnlyList<PolicySearchResult> results,
        string question,
        string jurisdiction = "US",
        string planType = "Commercial")
    {
        var options = new LocalRagOptions { MinimumRelevanceScore = 2.0 };
        var clock = new FixedClock(EvaluationClock);
        var audit = new InMemoryAuditService();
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

        return await service.EvaluateAsync(
            new(question, "synthetic-test-user", "relationship-aware-regression", jurisdiction, planType),
            default);
    }

    private sealed class FixedSearchService(IReadOnlyList<PolicySearchResult> results) : IPolicySearchService
    {
        public Task<IReadOnlyList<PolicySearchResult>> SearchAsync(
            PolicySearchRequest request, CancellationToken cancellationToken) => Task.FromResult(results);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
