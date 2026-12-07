using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.UseCases;
using PolicyCopilot.Application.Validation;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.UnitTests;

public sealed class QuestionScopedEvidenceResolverTests
{
    private static readonly DateOnly EvaluationDate = new(2026, 12, 3);
    private const string RiderQuestion =
        "What reporting deadline applies to urgent home rehabilitation for a member enrolled in the Home Therapy option?";
    private const string RiderText =
        "Scope: This fictional rider applies only to home rehabilitation for members enrolled in the Home Therapy option. " +
        "For home rehabilitation, this Aster Home Therapy Rider supersedes the Aster Home Rehabilitation Base Standard and changes the reporting deadline to 48 hours after service begins. " +
        "Every other base requirement continues unchanged.";
    private const string BaseText =
        "For urgent home rehabilitation, the member or representative must report the service within 24 hours after the service begins. " +
        "This base standard remains in force unless a supplemental rider changes a specific reporting requirement.";

    private readonly GroundedAnswerProposalValidator _validator = new();

    [Fact]
    public void BothRiderAndBaseSelected_ResolvesOnlyTheExplicitlySupersededRequirement()
    {
        var evidence = RiderAndBase();
        var result = Resolve(RiderQuestion, evidence, evidence, [Enrolled()]);

        Assert.True(result.Validation.Disposition == GroundedProposalValidationDisposition.Supported, Describe(result));
        Assert.Contains("48 hours", result.Validation.AcceptedAnswer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("24 hours", result.Validation.AcceptedAnswer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Every other base requirement continues unchanged", result.Validation.AcceptedAnswer,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("remains in force unless a supplemental rider", result.Validation.AcceptedAnswer,
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, result.Validation.Citations.Count);
        Assert.Contains(result.Validation.Citations,
            citation => citation.QuotedText.Contains("24 hours", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(["rider"], result.GoverningEvidenceIds);
        Assert.Equal(["base"], result.SupportingEvidenceIds);
    }

    [Fact]
    public void RiderOnlySelection_UsesIndependentPrecedenceFromTheRequestEvidence()
    {
        var evidence = RiderAndBase();
        var selected = evidence.Where(hit => hit.Chunk.Id == "rider").ToArray();

        var result = Resolve(RiderQuestion, selected, evidence, [Enrolled()]);

        Assert.Equal(GroundedProposalValidationDisposition.Supported, result.Validation.Disposition);
        Assert.Contains("48 hours", result.Validation.AcceptedAnswer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("24 hours", result.Validation.AcceptedAnswer, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, result.Validation.Citations.Count);
    }

    [Fact]
    public void BaseOnlySelection_DoesNotOverrideAnApplicableRiderInTheRequestEvidence()
    {
        var evidence = RiderAndBase();
        var selected = evidence.Where(hit => hit.Chunk.Id == "base").ToArray();

        var result = Resolve(RiderQuestion, selected, evidence, [Enrolled()]);

        Assert.NotEqual(GroundedProposalValidationDisposition.Supported, result.Validation.Disposition);
        Assert.Null(result.Validation.AcceptedAnswer);
        Assert.Contains(GroundedProposalValidationReason.RelatedPolicyEvidenceWasOmitted, result.Validation.Reasons);
    }

    [Theory]
    [InlineData(null, GroundedProposalValidationDisposition.Insufficient,
        GroundedProposalValidationReason.ConditionalMemberFactIsUnknown)]
    [InlineData(ExplicitMemberConditionStatus.NotEnrolled, GroundedProposalValidationDisposition.Inapplicable,
        GroundedProposalValidationReason.ConditionalMemberFactDoesNotApply)]
    public void UnknownOrNegativeEnrollment_DoesNotUseTheRider(
        ExplicitMemberConditionStatus? enrollment,
        GroundedProposalValidationDisposition expectedDisposition,
        GroundedProposalValidationReason expectedReason)
    {
        var evidence = RiderAndBase();
        IReadOnlyList<ExplicitMemberCondition>? memberConditions = enrollment is null
            ? null
            : [new ExplicitMemberCondition("Home Therapy option", enrollment.Value)];

        var result = Resolve(RiderQuestion, evidence, evidence, memberConditions);

        Assert.Equal(expectedDisposition, result.Validation.Disposition);
        Assert.Null(result.Validation.AcceptedAnswer);
        Assert.Contains(expectedReason, result.Validation.Reasons);
        Assert.Empty(result.Exclusions);
    }

    [Fact]
    public void ExpiredRiderIsExcludedAndTheActiveBaseRequirementRemainsOperative()
    {
        var baseEvidence = Hit("base", "Base Rehabilitation Standard", BaseText, document: 1);
        var expiredRider = Hit("expired-rider", "Notice Rider", RiderText, document: 2) with
        {
            Chunk = Hit("expired-rider", "Notice Rider", RiderText, document: 2).Chunk with
            {
                ExpirationDate = new DateOnly(2025, 12, 31)
            }
        };

        // The retrieval service removes expired documents before evidence selection.
        var result = Resolve(RiderQuestion, [baseEvidence], [baseEvidence], [Enrolled()]);

        Assert.True(result.Validation.Disposition == GroundedProposalValidationDisposition.Supported, Describe(result));
        Assert.Contains("24 hours", result.Validation.AcceptedAnswer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("48 hours", result.Validation.AcceptedAnswer, StringComparison.OrdinalIgnoreCase);
        Assert.False(expiredRider.Chunk.ExpirationDate >= EvaluationDate);
    }

    [Fact]
    public void UnchangedBaseRequirementRemainsInTheComposedAnswer()
    {
        var baseWithUnchangedRequirement = Hit("base", "Aster Home Rehabilitation Base Standard",
            BaseText + " The urgent home rehabilitation report must include the service start date.", document: 1);
        var evidence = new[]
        {
            Hit("rider", "Aster Home Therapy Rider", RiderText, document: 2),
            baseWithUnchangedRequirement
        };

        var result = Resolve(RiderQuestion, evidence, evidence, [Enrolled()]);

        Assert.True(result.Validation.Disposition == GroundedProposalValidationDisposition.Supported, Describe(result));
        Assert.Contains("48 hours", result.Validation.AcceptedAnswer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("24 hours", result.Validation.AcceptedAnswer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("must include the service start date", result.Validation.AcceptedAnswer,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UnresolvedContradictoryPoliciesRemainAnEscalationWithBothCitations()
    {
        var evidence = new[]
        {
            Hit("mri-allow", "MRI Standard",
                "Outpatient MRI is covered for diagnostic imaging when ordered by a treating clinician.", document: 3),
            Hit("mri-deny", "MRI Exclusion",
                "Outpatient MRI is prohibited for diagnostic imaging when ordered by a treating clinician.", document: 4)
        };
        var question = "Is outpatient MRI covered for diagnostic imaging in the Kestrel plan?";

        var result = Resolve(question, evidence, evidence, null);

        Assert.Equal(GroundedProposalValidationDisposition.UnresolvedConflict, result.Validation.Disposition);
        Assert.Null(result.Validation.AcceptedAnswer);
        Assert.Equal(2, result.Validation.Citations.Count);
        Assert.Equal(ReviewStatus.Pending, result.Validation.ReviewDisposition);
    }

    [Fact]
    public void ComplementaryRequirementsFromSeparatePoliciesAreBothPreserved()
    {
        var evidence = new[]
        {
            Hit("infusion-visits", "Home Infusion Standard",
                "A home infusion episode may include up to four nursing visits per week for medication administration.", document: 5),
            Hit("infusion-authorization", "Home Infusion Authorization Addendum",
                "Home infusion episodes require prior authorization before the first nursing visit.", document: 6)
        };
        var question = "What visit schedule applies to home infusion and when is prior authorization required?";

        var result = Resolve(question, evidence, evidence, null);

        Assert.Equal(GroundedProposalValidationDisposition.Supported, result.Validation.Disposition);
        Assert.Contains("four nursing visits per week", result.Validation.AcceptedAnswer,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("before the first nursing visit", result.Validation.AcceptedAnswer,
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, result.Validation.Citations.Count);
    }

    [Fact]
    public void PrecedenceDoesNotDependOnSelectedOrderOrRetrievalScore()
    {
        var evidence = new[]
        {
            Hit("base", "Aster Home Rehabilitation Base Standard", BaseText, document: 1, score: 999),
            Hit("rider", "Aster Home Therapy Rider", RiderText, document: 2, score: 0.01)
        };

        var result = Resolve(RiderQuestion, evidence, evidence, [Enrolled()]);

        Assert.True(result.Validation.Disposition == GroundedProposalValidationDisposition.Supported, Describe(result));
        Assert.Contains("48 hours", result.Validation.AcceptedAnswer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("24 hours", result.Validation.AcceptedAnswer, StringComparison.OrdinalIgnoreCase);
    }

    private (GroundedAnswerProposalValidationResult Validation,
        IReadOnlyDictionary<string, IReadOnlyList<string>> Exclusions,
        IReadOnlyList<string> GoverningEvidenceIds,
        IReadOnlyList<string> SupportingEvidenceIds,
        GroundedAnswerProposalValidationResult Preflight) Resolve(
        string question,
        IReadOnlyList<PolicySearchResult> selected,
        IReadOnlyList<PolicySearchResult> requestEvidence,
        IReadOnlyList<ExplicitMemberCondition>? memberConditions)
    {
        var context = new GroundedAnswerValidationContext(question, EvaluationDate, "Aster-State", "Aster-Choice",
            requestEvidence, memberConditions);
        var initial = _validator.Validate(GroundedAnswerProposalComposer.ComposeFromEvidenceSelection(selected), context);
        var exclusions = QuestionScopedEvidenceResolver.ResolveSupersededPassages(selected, initial);
        var proposal = GroundedAnswerProposalComposer.ComposeFromResolvedEvidence(selected, exclusions);
        var validation = _validator.Validate(proposal, context);
        var governing = exclusions.Count == 0
            ? selected.Select(hit => hit.Chunk.Id).ToArray()
            : selected.Where(hit => !exclusions.ContainsKey(hit.Chunk.Id)).Select(hit => hit.Chunk.Id)
                .Concat(initial.PrecedenceFindings.Where(finding => exclusions.ContainsKey(finding.SupersededEvidenceChunkId))
                    .Select(finding => finding.SupersedingEvidenceChunkId)).Distinct(StringComparer.Ordinal).ToArray();
        var supporting = initial.PrecedenceFindings.Where(finding => exclusions.ContainsKey(finding.SupersededEvidenceChunkId))
            .Select(finding => finding.SupersededEvidenceChunkId).Distinct(StringComparer.Ordinal).ToArray();
        return (validation, exclusions, governing, supporting, initial);
    }

    private static IReadOnlyList<PolicySearchResult> RiderAndBase() =>
    [
        Hit("rider", "Aster Home Therapy Rider", RiderText, document: 2),
        Hit("base", "Aster Home Rehabilitation Base Standard", BaseText, document: 1)
    ];

    private static ExplicitMemberCondition Enrolled() =>
        new("Home Therapy option", ExplicitMemberConditionStatus.Enrolled);

    private static string Describe((GroundedAnswerProposalValidationResult Validation,
        IReadOnlyDictionary<string, IReadOnlyList<string>> Exclusions,
        IReadOnlyList<string> GoverningEvidenceIds,
        IReadOnlyList<string> SupportingEvidenceIds,
        GroundedAnswerProposalValidationResult Preflight) result) =>
        $"Disposition={result.Validation.Disposition}; Reasons={string.Join(',', result.Validation.Reasons)}; " +
        $"Claims={string.Join(';', result.Validation.ClaimResults.Select(claim =>
            $"{claim.ClaimId}:{claim.Disposition}:{string.Join(',', claim.Reasons)}"))}; " +
        $"Excluded={string.Join(';', result.Exclusions.Select(pair => pair.Key + ':' + string.Join('|', pair.Value)))}; " +
        $"Preflight={result.Preflight.Disposition}:{string.Join(',', result.Preflight.Reasons)}; " +
        $"Precedence={result.Preflight.PrecedenceFindings.Count}; " +
        $"PreflightClaims={string.Join(';', result.Preflight.ClaimResults.Select(claim =>
            $"{claim.ClaimId}:{claim.Disposition}:{string.Join(',', claim.Reasons)}"))}";

    private static PolicySearchResult Hit(string id, string title, string content, int document, double score = 1)
    {
        var documentId = Guid.Parse($"00000000-0000-0000-0000-{document:000000000000}");
        return new PolicySearchResult(new PolicyChunk(id, documentId, title, content, "Section 1", 1, 0,
            new DateOnly(2025, 1, 1), null, "Aster-State", "Aster-Choice"), score, []);
    }
}
