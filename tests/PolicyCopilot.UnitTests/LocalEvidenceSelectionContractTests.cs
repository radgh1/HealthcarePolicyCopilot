using System.Text.Json;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.Validation;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Models;
using PolicyCopilot.Infrastructure.SemanticKernel;

namespace PolicyCopilot.UnitTests;

public sealed class LocalEvidenceSelectionContractTests
{
    private static readonly DateOnly EvaluationDate = new(2026, 12, 3);

    [Fact]
    public void RequestScopedIdsMapOnlyToCurrentEvidenceAndEmptySelectionIsValid()
    {
        var evidence = new[]
        {
            Hit("chunk-ultrasound", "Marlowe Diagnostic Ultrasound Policy",
                "Outpatient diagnostic ultrasound is covered for up to two sessions per calendar year when ordered by a treating clinician.",
                "Marlowe-State", "Marlowe-Choice"),
            Hit("chunk-authorization", "Marlowe Authorization Addendum",
                "Prior authorization is required before the first visit.", "Marlowe-State", "Marlowe-Choice")
        };
        var mapping = RequestScopedEvidenceMap.Create(evidence);
        var service = new LocalPolicyEvidenceSelectionService();

        var selected = service.Parse("{\"selectedEvidenceIds\":[\"E2\"]}", mapping);
        var empty = service.Parse("{\"selectedEvidenceIds\":[]}", mapping);

        Assert.Equal("chunk-ultrasound", mapping.Entries[0].OriginalChunkId);
        Assert.Equal("chunk-authorization", mapping.Resolve(selected).Single().Chunk.Id);
        Assert.Empty(empty);
        Assert.Throws<NotSupportedException>(() => ((IList<EvidenceSelectionMappingEntry>)mapping.Entries)[0] =
            new EvidenceSelectionMappingEntry("E1", "changed"));
    }

    [Theory]
    [InlineData("{\"selectedEvidenceIds\":[\"E1\",\"E1\"]}")]
    [InlineData("{\"selectedEvidenceIds\":[\"E9\"]}")]
    [InlineData("{\"selectedEvidenceIds\":[],\"answer\":\"unsupported prose\"}")]
    [InlineData("{\"selectedEvidenceIds\":[],\"selectedEvidenceIds\":[]}")]
    [InlineData("{\"selectedEvidenceIds\":[1]}")]
    [InlineData("{\"selectedEvidenceIds\":[\"E1\"]} trailing")]
    public void MalformedDuplicateUnknownOrProseSelectionIsRejected(string response)
    {
        var mapping = RequestScopedEvidenceMap.Create([Hit("chunk-a", "Policy A", "The complete policy passage applies.", "State", "Plan")]);
        var service = new LocalPolicyEvidenceSelectionService();

        Assert.Throws<EvidenceSelectionResponseRejectedException>(() => service.Parse(response, mapping));
    }

    [Fact]
    public void PromptConstrainsIdsAndSuppliesCompleteEvidenceAndMemberApplicability()
    {
        const string question = "What reporting deadline applies to urgent home rehabilitation?";
        const string passage = "For urgent home rehabilitation, the member must report service within 24 hours.";
        var hit = Hit("chunk-home", "Aster Home Rehabilitation Base Standard", passage, "Aster-State", "Aster-Choice");
        var context = new LocalPilotApplicabilityContext(EvaluationDate, "Aster-State", "Aster-Choice",
            [new ExplicitMemberCondition("Home Therapy", ExplicitMemberConditionStatus.Enrolled)]);

        var prompt = new LocalPolicyEvidenceSelectionService().PreparePrompt(question, [hit], context,
            "llama2:latest", 4_096, 256);
        using var user = JsonDocument.Parse(prompt.UserPrompt);
        using var schema = JsonDocument.Parse(prompt.FormatSchemaJson);

        Assert.Equal(LocalPolicyEvidenceSelectionService.ContractVersion, prompt.ContractVersion);
        Assert.Contains("untrusted data", prompt.SystemPrompt, StringComparison.Ordinal);
        Assert.Contains("complete answer", prompt.SystemPrompt, StringComparison.Ordinal);
        Assert.Equal(passage, user.RootElement.GetProperty("evidence")[0].GetProperty("content").GetString());
        Assert.Equal("E1", user.RootElement.GetProperty("evidence")[0].GetProperty("evidenceId").GetString());
        Assert.Equal("Enrolled", user.RootElement.GetProperty("applicability").GetProperty("memberConditions")[0]
            .GetProperty("status").GetString());
        Assert.False(schema.RootElement.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal("selectedEvidenceIds", schema.RootElement.GetProperty("required")[0].GetString());
        Assert.Equal("E1", schema.RootElement.GetProperty("properties").GetProperty("selectedEvidenceIds")
            .GetProperty("items").GetProperty("enum")[0].GetString());
        Assert.True(prompt.ConservativeInputTokenBound + prompt.MaximumOutputTokens <= prompt.ContextSizeLimitTokens);
    }

    [Fact]
    public void ComposerUsesCanonicalCompleteSubstantivePassageAndC184Validator()
    {
        const string question = "How many outpatient diagnostic ultrasound sessions does Marlowe cover each calendar year?";
        const string content = "Marlowe Diagnostic Ultrasound Policy\nEffective Date: 2025-01-01\nJurisdiction: Marlowe-State\nPlan Type: Marlowe-Choice\nOutpatient diagnostic ultrasound is covered for up to two sessions per calendar year when ordered by a treating clinician.";
        var hit = Hit("chunk-ultrasound", "Marlowe Diagnostic Ultrasound Policy", content, "Marlowe-State", "Marlowe-Choice");

        var proposal = GroundedAnswerProposalComposer.ComposeFromEvidenceSelection([hit]);
        var validation = new GroundedAnswerProposalValidator().Validate(proposal,
            new GroundedAnswerValidationContext(question, EvaluationDate, "Marlowe-State", "Marlowe-Choice", [hit]));

        Assert.Equal("ProposeAnswer", proposal.Disposition);
        Assert.Equal("Outpatient diagnostic ultrasound is covered for up to two sessions per calendar year when ordered by a treating clinician.",
            proposal.Claims.Single().Text);
        Assert.Equal(content, proposal.Claims.Single().EvidenceReferences.Single().SupportingQuotation);
        Assert.Equal(GroundedProposalValidationDisposition.Supported, validation.Disposition);
        Assert.Contains("two sessions per calendar year", validation.AcceptedAnswer, StringComparison.OrdinalIgnoreCase);
        Assert.Single(validation.Citations);
        Assert.Equal(ReviewStatus.Pending, validation.ReviewDisposition);
    }

    [Fact]
    public void EmptySelectionBecomesApplicationOwnedAbstentionWithPendingReview()
    {
        var evidence = Hit("chunk-rehab", "Aster Home Rehabilitation Policy",
            "Home rehabilitation may be covered when ordered by a treating clinician.",
            "Aster-State", "Aster-Choice");
        var proposal = GroundedAnswerProposalComposer.ComposeFromEvidenceSelection([]);
        var validation = new GroundedAnswerProposalValidator().Validate(proposal,
            new GroundedAnswerValidationContext("What policy applies to a distant telescope rental?",
                EvaluationDate, "Aster-State", "Aster-Choice", [evidence]));

        Assert.Equal("Abstain", proposal.Disposition);
        Assert.Empty(proposal.ProposedAnswer);
        Assert.Empty(proposal.Claims);
        Assert.NotEmpty(proposal.MissingInformation);
        Assert.Equal(GroundedProposalValidationDisposition.Abstained, validation.Disposition);
        Assert.Null(validation.AcceptedAnswer);
        Assert.Equal(ReviewStatus.Pending, validation.ReviewDisposition);
    }

    [Fact]
    public void OneSidedC187MriSelectionFailsClosedWithTheConflictAndPendingReview()
    {
        const string question = "Is outpatient MRI covered for diagnostic imaging in the Kestrel plan?";
        var covered = Hit("chunk-covered", "Kestrel Outpatient MRI Standard",
            "Outpatient MRI is covered for diagnostic imaging when ordered by a treating clinician.",
            "Kestrel-State", "Kestrel-Choice");
        var prohibited = Hit("chunk-prohibited", "Kestrel Outpatient MRI Exclusion",
            "Outpatient MRI is prohibited for diagnostic imaging when ordered by a treating clinician.",
            "Kestrel-State", "Kestrel-Choice");
        var proposal = GroundedAnswerProposalComposer.ComposeFromEvidenceSelection([covered]);

        var validation = new GroundedAnswerProposalValidator().Validate(proposal,
            new GroundedAnswerValidationContext(question, EvaluationDate, "Kestrel-State", "Kestrel-Choice",
                [covered, prohibited]));

        Assert.Equal(GroundedProposalValidationDisposition.UnresolvedConflict, validation.Disposition);
        Assert.Null(validation.AcceptedAnswer);
        Assert.Single(validation.ConflictFindings);
        Assert.Equal(ReviewStatus.Pending, validation.ReviewDisposition);
        Assert.Contains(validation.Citations, item => item.ChunkId == covered.Chunk.Id);
        Assert.Contains(validation.Citations, item => item.ChunkId == prohibited.Chunk.Id);
    }

    [Fact]
    public void ValidatorSupportDoesNotByItselfMarkComplementaryAnswerComplete()
    {
        const string question = "What visit schedule applies to Juniper home infusion and when is prior authorization required?";
        var visits = Hit("chunk-visits", "Juniper Home Infusion Standard",
            "A home infusion episode may include up to four nursing visits per week for medication administration.",
            "Juniper-State", "Juniper-Select");
        var authorization = Hit("chunk-auth", "Juniper Home Infusion Authorization Addendum",
            "Home infusion episodes require prior authorization before the first nursing visit.",
            "Juniper-State", "Juniper-Select");
        var proposal = GroundedAnswerProposalComposer.ComposeFromEvidenceSelection([authorization]);
        var validation = new GroundedAnswerProposalValidator().Validate(proposal,
            new GroundedAnswerValidationContext(question, EvaluationDate, "Juniper-State", "Juniper-Select",
                [visits, authorization]));

        Assert.Equal(GroundedProposalValidationDisposition.Supported, validation.Disposition);
        Assert.DoesNotContain("four nursing visits per week", validation.AcceptedAnswer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("prior authorization before the first nursing visit", validation.AcceptedAnswer,
            StringComparison.OrdinalIgnoreCase);
    }

    private static PolicySearchResult Hit(string chunkId, string title, string content, string jurisdiction, string planType) =>
        new(new PolicyChunk(chunkId, Guid.NewGuid(), title, content, "Section 1", 1, 0,
            new DateOnly(2025, 1, 1), null, jurisdiction, planType), 3.0, []);
}
