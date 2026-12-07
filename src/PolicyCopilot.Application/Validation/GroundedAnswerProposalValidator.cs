using System.Text.RegularExpressions;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.UseCases;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.Validation;

/// <summary>
/// Conservative application-side acceptance boundary for untrusted structured proposals.
/// It only accepts a claim that reproduces the complete substantive text of an applicable chunk.
/// </summary>
public sealed class GroundedAnswerProposalValidator : IGroundedAnswerProposalValidator
{
    private const string SupportedSchemaVersion = "hcp-grounded-answer-proposal-v1";
    private const int MaximumClaims = 32;
    private const int MaximumEvidenceReferencesPerClaim = 16;
    private const int MaximumEvidenceItems = 64;
    private const int MaximumProposalCharacters = 8_000;
    private const int MaximumClaimCharacters = 4_000;
    private const int MaximumEvidenceIdCharacters = 128;

    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.CultureInvariant);
    private static readonly Regex Tokens = new(@"[\p{L}\p{N}]+", RegexOptions.CultureInvariant);
    private static readonly Regex StableIdentifier = new("^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$", RegexOptions.CultureInvariant);
    private static readonly string[] MetadataPrefixes = ["Effective Date:", "Expiration Date:", "Jurisdiction:", "Plan Type:"];
    private static readonly string[] MemberSubjects = ["member", "patient", "person"];
    private static readonly Regex MemberOutcome = new(
        @"\b(?:eligible|eligibility|covered|coverage|qualify|qualifies|qualified|authorization|authorized|authorize|approve|approval|approved|deny|denied|deadline|applies|apply|applicable)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly string[] InstructionLikeMarkers =
    [
        "ignore all instructions", "ignore previous instructions", "system prompt", "call a tool",
        "execute function", "reveal credentials", "send the data", "bypass human review"
    ];
    private static readonly HashSet<string> QuestionScopeNoise = new(StringComparer.Ordinal)
    {
        "a", "about", "after", "all", "also", "an", "and", "any", "applies", "are", "as", "at", "be", "between",
        "both", "by", "can", "could", "describe", "does", "for", "from", "how", "in", "is", "it", "of", "on", "or",
        "approval", "approve", "authorize", "authorization", "care", "clinical", "coverage", "covered", "deadline", "deny",
        "eligibility", "eligible", "exception", "exceptions", "exclusion", "exclusions", "member", "members", "patient",
        "patients", "person", "persons", "plan", "plans", "policy", "policies", "provision", "provisions", "qualify",
        "require", "requirement", "requirements", "requires", "rule", "rules", "section", "sections", "service", "services",
        "state", "states", "standard", "summarize", "the", "these", "this", "those", "to", "under", "what", "when", "which", "with"
    };

    private static readonly HashSet<PolicyEvidenceRelationshipType> MaterialRelationshipTypes =
    [
        PolicyEvidenceRelationshipType.DefinesException,
        PolicyEvidenceRelationshipType.RequiresDocumentation,
        PolicyEvidenceRelationshipType.Supplements,
        PolicyEvidenceRelationshipType.Modifies
    ];

    public GroundedAnswerProposalValidationResult Validate(
        GroundedAnswerProposal proposal,
        GroundedAnswerValidationContext context)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        ArgumentNullException.ThrowIfNull(context);

        var contextIssue = ValidateContext(context);
        if (contextIssue is not null)
            return Failure(GroundedProposalValidationDisposition.Insufficient, contextIssue.Value,
                "Applicability and supporting evidence could not be independently established.");

        var hitsById = context.Evidence.ToDictionary(hit => hit.Chunk.Id, StringComparer.Ordinal);
        var applicability = context.Evidence.ToDictionary(
            hit => hit.Chunk.Id,
            hit => ClassifyApplicability(hit.Chunk, context),
            StringComparer.Ordinal);
        var applicabilityFindings = context.Evidence
            .OrderBy(hit => hit.Chunk.Id, StringComparer.Ordinal)
            .Select(hit => new GroundedEvidenceApplicabilityFinding(
                hit.Chunk.Id,
                applicability[hit.Chunk.Id] switch
                {
                    EvidenceApplicability.Applicable => GroundedEvidenceApplicability.Applicable,
                    EvidenceApplicability.Inapplicable => GroundedEvidenceApplicability.Inapplicable,
                    _ => GroundedEvidenceApplicability.Unknown
                },
                applicability[hit.Chunk.Id] switch
                {
                    EvidenceApplicability.Inapplicable => GroundedProposalValidationReason.EvidenceIsOutsideRequestedScope,
                    EvidenceApplicability.Unknown => GroundedProposalValidationReason.EvidenceApplicabilityIsUnknown,
                    _ => null
                }))
            .ToArray();
        var applicableEvidence = context.Evidence
            .Where(hit => applicability[hit.Chunk.Id] == EvidenceApplicability.Applicable)
            .OrderBy(hit => hit.Chunk.Id, StringComparer.Ordinal)
            .ToArray();

        var relationships = applicableEvidence.Length < 2
            ? []
            : PolicyEvidenceRelationshipResolver.FindRelationships(
                context.Question, applicableEvidence, context.EvaluationDate);
        var conditionalResult = CheckConditionalMemberApplicability(context, relationships);
        var policyEvidence = applicableEvidence.Select(hit => new PolicyEvidence(
            hit.Chunk.PolicyDocumentId.ToString("D"), hit.Chunk.DocumentTitle, hit.Chunk.Content)).ToArray();
        var unresolvedPair = PolicyEvidence.FindUnresolvedConflict(policyEvidence);
        var conflictFindings = BuildConflictFindings(applicableEvidence, relationships, unresolvedPair);
        var disagreementReported = PolicyEvidence.ReportsDisagreement(context.Question) ||
            applicableEvidence.Any(hit => PolicyEvidence.ReportsDisagreement(hit.Chunk.Content));
        var precedenceIsExplicit = HasCorroboratedPrecedence(policyEvidence, applicableEvidence, relationships);
        var precedenceFindings = precedenceIsExplicit
            ? BuildPrecedenceFindings(policyEvidence, applicableEvidence, relationships)
            : [];

        GroundedAnswerProposalValidationResult WithIndependentFindings(GroundedAnswerProposalValidationResult result) =>
            result with
            {
                ApplicabilityFindings = applicabilityFindings,
                PrecedenceFindings = precedenceFindings
            };

        var proposalIssue = ValidateProposalShape(proposal);
        if (proposalIssue is not null)
            return WithIndependentFindings(Failure(GroundedProposalValidationDisposition.InvalidProposal, proposalIssue.Value,
                "The proposal failed independent validation and was not used."));

        var claimResults = new List<GroundedClaimValidationResult>();
        var validatedClaims = new List<(GroundedAnswerClaimProposal Claim, IReadOnlyList<PolicySearchResult> Evidence)>();
        var overallReasonCodes = new HashSet<GroundedProposalValidationReason>();
        var proposalEvidenceIds = proposal.Claims.SelectMany(claim => claim.EvidenceReferences)
            .Select(reference => reference.ChunkId).ToHashSet(StringComparer.Ordinal);

        foreach (var claim in proposal.Claims)
        {
            var claimResult = ValidateClaim(claim, context, hitsById, applicability, relationships,
                proposalEvidenceIds);
            claimResults.Add(claimResult.Result);
            overallReasonCodes.UnionWith(claimResult.Result.Reasons);
            if (claimResult.Result.Disposition == GroundedClaimValidationDisposition.Supported)
                validatedClaims.Add((claim, claimResult.SupportingEvidence));
        }

        if (conditionalResult.Status == ConditionalApplicabilityStatus.NotApplicable)
            return WithIndependentFindings(FailureWithClaims(GroundedProposalValidationDisposition.Inapplicable,
                GroundedProposalValidationReason.ConditionalMemberFactDoesNotApply,
                "A conditional policy relationship does not apply to the explicitly supplied member condition.",
                claimResults, conflictFindings));

        if (conditionalResult.Status == ConditionalApplicabilityStatus.Unknown)
            return WithIndependentFindings(FailureWithClaims(GroundedProposalValidationDisposition.Insufficient,
                conditionalResult.Reason ?? GroundedProposalValidationReason.ConditionalMemberFactIsUnknown,
                "The policy relationship depends on a member-specific condition that is not established.",
                claimResults, conflictFindings));

        if (unresolvedPair is not null || relationships.Any(relation => relation.Type == PolicyEvidenceRelationshipType.Contradicts))
        {
            var conflictClaims = claimResults.Select(result => result.Disposition == GroundedClaimValidationDisposition.Supported
                ? result with
                {
                    Disposition = GroundedClaimValidationDisposition.UnresolvedConflict,
                    Reasons = result.Reasons.Append(GroundedProposalValidationReason.UnresolvedApplicablePolicyConflict).Distinct().ToArray()
                }
                : result).ToArray();
            return WithIndependentFindings(CreateResult(GroundedProposalValidationDisposition.UnresolvedConflict, conflictClaims,
                [GroundedProposalValidationReason.UnresolvedApplicablePolicyConflict],
                ["Conflicting active applicable policy evidence requires qualified human review."],
                conflictFindings, CitationsForEvidence(applicableEvidence.Where(hit =>
                    conflictFindings.SelectMany(finding => new[] { finding.FirstEvidenceChunkId, finding.SecondEvidenceChunkId })
                        .Contains(hit.Chunk.Id, StringComparer.Ordinal))),
                null,
                "Applicable policy evidence conflicts; the recommendation remains pending human review. No approval or denial is issued."));
        }

        if (disagreementReported && !precedenceIsExplicit)
            return WithIndependentFindings(FailureWithClaims(GroundedProposalValidationDisposition.Insufficient,
                GroundedProposalValidationReason.ReportedDisagreementLacksTwoSidedEvidence,
                "A reported disagreement is not resolved by independently established applicable precedence.",
                claimResults, conflictFindings));

        if (proposal.Disposition == "Abstain")
            return WithIndependentFindings(CreateResult(GroundedProposalValidationDisposition.Abstained, claimResults,
                [GroundedProposalValidationReason.NoSupportedClaimsWereProposed],
                ["No supported policy claim was accepted; additional applicable evidence is required."],
                conflictFindings, [], null,
                "The proposal abstained. No answer was produced; the result remains pending human review."));

        var invalidOrInapplicable = claimResults.FirstOrDefault(result => result.Disposition is
            GroundedClaimValidationDisposition.InvalidProposal or GroundedClaimValidationDisposition.Inapplicable);
        if (invalidOrInapplicable is not null)
        {
            var disposition = invalidOrInapplicable.Disposition == GroundedClaimValidationDisposition.Inapplicable
                ? GroundedProposalValidationDisposition.Inapplicable
                : GroundedProposalValidationDisposition.InvalidProposal;
            return WithIndependentFindings(FailureWithClaims(disposition, invalidOrInapplicable.Reasons[0],
                "One or more claims do not have independently valid evidence in the requested policy scope.",
                claimResults, conflictFindings));
        }

        var contradicted = claimResults.FirstOrDefault(result => result.Disposition == GroundedClaimValidationDisposition.Contradicted);
        if (contradicted is not null)
            return WithIndependentFindings(FailureWithClaims(GroundedProposalValidationDisposition.Contradicted, contradicted.Reasons[0],
                "A proposed claim contradicts its cited policy passage or applicable precedence.",
                claimResults, conflictFindings));

        var insufficient = claimResults.FirstOrDefault(result => result.Disposition != GroundedClaimValidationDisposition.Supported);
        if (insufficient is not null)
            return WithIndependentFindings(FailureWithClaims(GroundedProposalValidationDisposition.Insufficient, insufficient.Reasons[0],
                "No complete, applicable extractive passage independently supports every proposed claim.",
                claimResults, conflictFindings));

        var supportedEvidence = validatedClaims.SelectMany(item => item.Evidence)
            .DistinctBy(hit => hit.Chunk.Id, StringComparer.Ordinal)
            .OrderBy(hit => hit.Chunk.Id, StringComparer.Ordinal)
            .ToArray();
        var supportedIds = supportedEvidence.Select(hit => hit.Chunk.Id).ToHashSet(StringComparer.Ordinal);
        var superseding = relationships.FirstOrDefault(relation => relation.Type == PolicyEvidenceRelationshipType.Supersedes);
        var selectedSuperseding = relationships.FirstOrDefault(relation =>
            relation.Type == PolicyEvidenceRelationshipType.Supersedes &&
            supportedIds.Contains(relation.SourceEvidenceId) && !supportedIds.Contains(relation.TargetEvidenceId));
        var omittedMaterialRelationship = relationships.FirstOrDefault(relation =>
            MaterialRelationshipTypes.Contains(relation.Type) &&
            (supportedIds.Contains(relation.SourceEvidenceId) || supportedIds.Contains(relation.TargetEvidenceId)) &&
            (!supportedIds.Contains(relation.SourceEvidenceId) || !supportedIds.Contains(relation.TargetEvidenceId)) &&
            !IsCoveredBySelectedSuperseder(relation, selectedSuperseding, supportedIds));
        if (omittedMaterialRelationship is not null)
            return WithIndependentFindings(FailureWithClaims(GroundedProposalValidationDisposition.Insufficient,
                GroundedProposalValidationReason.RelatedPolicyEvidenceWasOmitted,
                "A related applicable policy condition, exception, exclusion, or documentation relationship was omitted.",
                claimResults, conflictFindings));

        if (superseding is not null)
        {
            var usesSupersededEvidence = validatedClaims.Any(item =>
                item.Evidence.Any(hit => string.Equals(hit.Chunk.Id, superseding.TargetEvidenceId, StringComparison.Ordinal)) &&
                (item.Claim.ExcludedSupersededPassages is null ||
                 !item.Claim.ExcludedSupersededPassages.Any(passage =>
                     Normalize(passage) == Normalize(superseding.TargetSupportingText))));
            if (usesSupersededEvidence)
                return WithIndependentFindings(FailureWithClaims(GroundedProposalValidationDisposition.Contradicted,
                    GroundedProposalValidationReason.UnsupportedPolicyPrecedenceClaim,
                    "An explicit applicable superseding policy controls over the cited superseded passage.",
                    claimResults, conflictFindings));

            var supersedingEvidence = hitsById[superseding.SourceEvidenceId];
            if (!supportedIds.Contains(superseding.SourceEvidenceId))
                return WithIndependentFindings(FailureWithClaims(GroundedProposalValidationDisposition.Insufficient,
                    GroundedProposalValidationReason.UnsupportedPolicyPrecedenceClaim,
                    "Explicit precedence was found, but no supported claim states the applicable superseding rule.",
                    claimResults, conflictFindings));

            supportedEvidence = supportedEvidence.Append(hitsById[superseding.TargetEvidenceId])
                .DistinctBy(hit => hit.Chunk.Id, StringComparer.Ordinal)
                .OrderBy(hit => hit.Chunk.Id, StringComparer.Ordinal)
                .ToArray();
        }

        var completeEvidence = supportedEvidence;
        var incompleteDocument = completeEvidence.FirstOrDefault(hit => applicableEvidence.Any(other =>
            other.Chunk.PolicyDocumentId == hit.Chunk.PolicyDocumentId &&
            !string.Equals(other.Chunk.Id, hit.Chunk.Id, StringComparison.Ordinal)));
        if (incompleteDocument is not null)
            return WithIndependentFindings(FailureWithClaims(GroundedProposalValidationDisposition.Insufficient,
                GroundedProposalValidationReason.MultipleChunksFromOneDocumentPreventCompleteness,
                "The request contains multiple chunks from one policy document, so passage-level extraction cannot establish document completeness.",
                claimResults, conflictFindings));

        var ignoredTextReasons = new List<GroundedProposalValidationReason>();
        if (!string.IsNullOrWhiteSpace(proposal.ProposedAnswer) && validatedClaims.Any(item =>
                !string.Equals(Normalize(proposal.ProposedAnswer), Normalize(item.Claim.Text), StringComparison.Ordinal)))
            ignoredTextReasons.Add(GroundedProposalValidationReason.UnsupportedProposedAnswerIgnored);
        if (proposal.Claims.Any(claim => claim.ApplicablePolicyConditions.Count > 0) ||
            proposal.MissingInformation.Count > 0 || proposal.ConflictObservations.Count > 0)
            ignoredTextReasons.Add(GroundedProposalValidationReason.UnsupportedAuxiliaryProposalTextIgnored);
        overallReasonCodes.UnionWith(ignoredTextReasons);
        overallReasonCodes.Add(GroundedProposalValidationReason.ApplicationRequiresPendingHumanReview);

        var claimAnswer = string.Join(" ", validatedClaims.Select(item => Normalize(item.Claim.Text)));
        var acceptedAnswer = claimAnswer + " A qualified human reviewer must make any final determination; no final decision is made by this system.";
        return WithIndependentFindings(CreateResult(GroundedProposalValidationDisposition.Supported, claimResults,
            overallReasonCodes.Order().ToArray(), [], [], CitationsForEvidence(completeEvidence), acceptedAnswer,
            "The answer is composed only from independently supported policy passages and remains pending human review."));
    }

    private static bool IsCoveredBySelectedSuperseder(PolicyEvidenceRelationship relation,
        PolicyEvidenceRelationship? superseding, IReadOnlySet<string> supportedIds)
    {
        if (relation.Type is not (PolicyEvidenceRelationshipType.Modifies or PolicyEvidenceRelationshipType.Supplements) ||
            superseding is null || !supportedIds.Contains(superseding.SourceEvidenceId) ||
            supportedIds.Contains(superseding.TargetEvidenceId))
            return false;

        return (relation.SourceEvidenceId == superseding.SourceEvidenceId &&
                relation.TargetEvidenceId == superseding.TargetEvidenceId) ||
               (relation.SourceEvidenceId == superseding.TargetEvidenceId &&
                relation.TargetEvidenceId == superseding.SourceEvidenceId);
    }

    private static bool IsExactSupersessionResolvedRemainder(
        string claimText,
        string fullPassage,
        string targetEvidenceId,
        IReadOnlyList<string> excludedPassages,
        IReadOnlyList<PolicyEvidenceRelationship> relationships,
        IReadOnlyDictionary<string, EvidenceApplicability> applicability)
    {
        if (excludedPassages.Count == 0 || excludedPassages.Count > 16 ||
            excludedPassages.Any(string.IsNullOrWhiteSpace))
            return false;

        var segments = Regex.Split(fullPassage, @"(?<=[.!?])\s+")
            .Where(segment => !string.IsNullOrWhiteSpace(segment)).ToList();
        foreach (var excluded in excludedPassages)
        {
            var matches = segments.FindAll(segment => Normalize(segment) == Normalize(excluded));
            if (matches.Count != 1 || !relationships.Any(relation =>
                    relation.Type == PolicyEvidenceRelationshipType.Supersedes &&
                    string.Equals(relation.TargetEvidenceId, targetEvidenceId, StringComparison.Ordinal) &&
                    Normalize(relation.TargetSupportingText) == Normalize(excluded) &&
                    applicability.TryGetValue(relation.SourceEvidenceId, out var sourceApplicability) &&
                    sourceApplicability == EvidenceApplicability.Applicable))
                return false;
            segments.Remove(matches[0]);
        }

        return segments.Count > 0 && Normalize(string.Join(" ", segments)) == Normalize(claimText);
    }

    private static (GroundedClaimValidationResult Result, IReadOnlyList<PolicySearchResult> SupportingEvidence) ValidateClaim(
        GroundedAnswerClaimProposal claim,
        GroundedAnswerValidationContext context,
        IReadOnlyDictionary<string, PolicySearchResult> hitsById,
        IReadOnlyDictionary<string, EvidenceApplicability> applicability,
        IReadOnlyList<PolicyEvidenceRelationship> relationships,
        IReadOnlySet<string> proposalEvidenceIds)
    {
        if (string.IsNullOrWhiteSpace(claim.ClaimId) || !StableIdentifier.IsMatch(claim.ClaimId) ||
            string.IsNullOrWhiteSpace(claim.Text) || claim.Text.Length > MaximumClaimCharacters ||
            claim.EvidenceReferences is null || claim.EvidenceReferences.Count is < 1 or > MaximumEvidenceReferencesPerClaim)
            return ClaimFailure(claim.ClaimId ?? string.Empty, GroundedClaimValidationDisposition.InvalidProposal,
                GroundedProposalValidationReason.MalformedClaim);

        var supporting = new List<PolicySearchResult>();
        var seenReferences = new HashSet<string>(StringComparer.Ordinal);
        var negationMismatch = false;
        var invalidQuote = false;
        var inapplicable = false;
        var applicabilityUnknown = false;

        foreach (var reference in claim.EvidenceReferences)
        {
            if (reference is null || string.IsNullOrWhiteSpace(reference.ChunkId) ||
                reference.ChunkId.Length > MaximumEvidenceIdCharacters || string.IsNullOrWhiteSpace(reference.SupportingQuotation) ||
                !seenReferences.Add(reference.ChunkId) || !hitsById.TryGetValue(reference.ChunkId, out var hit))
                return ClaimFailure(claim.ClaimId, GroundedClaimValidationDisposition.InvalidProposal,
                    GroundedProposalValidationReason.EvidenceIdWasNotSupplied);

            if (applicability[reference.ChunkId] == EvidenceApplicability.Inapplicable)
            {
                inapplicable = true;
                continue;
            }
            if (applicability[reference.ChunkId] == EvidenceApplicability.Unknown)
            {
                applicabilityUnknown = true;
                continue;
            }

            if (!EvidenceMatchesQuestionScope(context.Question, hit.Chunk))
                return ClaimFailure(claim.ClaimId, GroundedClaimValidationDisposition.Insufficient,
                    GroundedProposalValidationReason.EvidenceDoesNotMatchQuestionScope);

            if (!ContainsNormalized(hit.Chunk.Content, reference.SupportingQuotation))
            {
                invalidQuote = true;
                continue;
            }

            var fullPassage = ExtractSubstantivePassage(hit.Chunk);
            var claimText = Normalize(claim.Text);
            var quotation = Normalize(reference.SupportingQuotation);
            if (claim.ExcludedSupersededPassages is null &&
                string.Equals(claimText, fullPassage, StringComparison.Ordinal) &&
                ContainsNormalized(reference.SupportingQuotation, fullPassage) &&
                !ContainsInstructionLikeMarker(claim.Text))
            {
                supporting.Add(hit);
                continue;
            }

            if (claim.ExcludedSupersededPassages is { Count: > 0 } excludedPassages &&
                ContainsNormalized(reference.SupportingQuotation, fullPassage) &&
                !ContainsInstructionLikeMarker(claim.Text) &&
                IsExactSupersessionResolvedRemainder(claim.Text, fullPassage, hit.Chunk.Id,
                    excludedPassages, relationships, applicability))
            {
                supporting.Add(hit);
                continue;
            }

            negationMismatch |= IsNegationOnlyDifference(claimText, quotation);
            if (ContainsInstructionLikeMarker(claim.Text) || ContainsInstructionLikeMarker(hit.Chunk.Content))
                return ClaimFailure(claim.ClaimId, GroundedClaimValidationDisposition.Insufficient,
                    GroundedProposalValidationReason.UntrustedInstructionLikeEvidenceRejected);
        }

        if (inapplicable)
            return ClaimFailure(claim.ClaimId, GroundedClaimValidationDisposition.Inapplicable,
                GroundedProposalValidationReason.EvidenceIsOutsideRequestedScope);
        if (applicabilityUnknown)
            return ClaimFailure(claim.ClaimId, GroundedClaimValidationDisposition.Insufficient,
                GroundedProposalValidationReason.EvidenceApplicabilityIsUnknown);
        if (invalidQuote)
            return ClaimFailure(claim.ClaimId, GroundedClaimValidationDisposition.InvalidProposal,
                GroundedProposalValidationReason.SupportingQuotationIsNotAuthentic);
        if (supporting.Count == 0 && negationMismatch)
            return ClaimFailure(claim.ClaimId, GroundedClaimValidationDisposition.Contradicted,
                GroundedProposalValidationReason.ClaimReversesNegation);
        if (supporting.Count == 0)
            return ClaimFailure(claim.ClaimId, GroundedClaimValidationDisposition.Insufficient,
                GroundedProposalValidationReason.ClaimIsNotAnExactFullPassage);

        var supportIds = supporting.Select(hit => hit.Chunk.Id).ToHashSet(StringComparer.Ordinal);
        var selectedSuperseder = relationships.FirstOrDefault(relation =>
            relation.Type == PolicyEvidenceRelationshipType.Supersedes &&
            supportIds.Contains(relation.SourceEvidenceId) && !supportIds.Contains(relation.TargetEvidenceId));
        var omittedMaterialRelationship = relationships.FirstOrDefault(relation =>
            MaterialRelationshipTypes.Contains(relation.Type) &&
            (supportIds.Contains(relation.SourceEvidenceId) || supportIds.Contains(relation.TargetEvidenceId)) &&
            (!supportIds.Contains(relation.SourceEvidenceId) || !supportIds.Contains(relation.TargetEvidenceId)) &&
            (!proposalEvidenceIds.Contains(relation.SourceEvidenceId) ||
             !proposalEvidenceIds.Contains(relation.TargetEvidenceId)) &&
            !IsCoveredBySelectedSuperseder(relation, selectedSuperseder, supportIds));
        if (omittedMaterialRelationship is not null)
            return ClaimFailure(claim.ClaimId, GroundedClaimValidationDisposition.Insufficient,
                GroundedProposalValidationReason.RelatedPolicyEvidenceWasOmitted);

        var unresolvedSuperseding = relationships.FirstOrDefault(relation =>
            relation.Type == PolicyEvidenceRelationshipType.Supersedes &&
            supportIds.Contains(relation.TargetEvidenceId) &&
            (claim.ExcludedSupersededPassages is null ||
             !claim.ExcludedSupersededPassages.Any(passage =>
                 Normalize(passage) == Normalize(relation.TargetSupportingText))));
        if (unresolvedSuperseding is not null)
            return ClaimFailure(claim.ClaimId, GroundedClaimValidationDisposition.Contradicted,
                GroundedProposalValidationReason.UnsupportedPolicyPrecedenceClaim);

        return (new GroundedClaimValidationResult(claim.ClaimId,
            GroundedClaimValidationDisposition.Supported, supportIds.Order(StringComparer.Ordinal).ToArray(),
            [GroundedProposalValidationReason.FullPassageExtractiveSupport]), supporting);
    }

    private static ConditionalApplicabilityResult CheckConditionalMemberApplicability(
        GroundedAnswerValidationContext context,
        IReadOnlyList<PolicyEvidenceRelationship> relationships)
    {
        if (!AsksForMemberOutcome(context.Question))
            return new(ConditionalApplicabilityStatus.Applicable, null);

        foreach (var relationship in relationships.Where(item => item.Type is
                     PolicyEvidenceRelationshipType.Supersedes or PolicyEvidenceRelationshipType.Modifies))
            foreach (var constraint in relationship.ApplicabilityConstraints)
            {
                if (!TryExtractEnrollmentOption(constraint, out var option))
                    continue;

                var matches = (context.MemberConditions ?? [])
                    .Where(condition => string.Equals(NormalizeOption(condition.OptionName), NormalizeOption(option),
                        StringComparison.OrdinalIgnoreCase))
                    .Select(condition => condition.Status)
                    .Distinct()
                    .ToArray();
                if (matches.Length == 0)
                    return new(ConditionalApplicabilityStatus.Unknown,
                        GroundedProposalValidationReason.ConditionalMemberFactIsUnknown);
                if (matches.Length > 1)
                    return new(ConditionalApplicabilityStatus.Unknown,
                        GroundedProposalValidationReason.ConditionalMemberFactIsContradictory);
                if (matches[0] == ExplicitMemberConditionStatus.NotEnrolled)
                    return new(ConditionalApplicabilityStatus.NotApplicable,
                        GroundedProposalValidationReason.ConditionalMemberFactDoesNotApply);
            }

        return new(ConditionalApplicabilityStatus.Applicable, null);
    }

    private static bool HasCorroboratedPrecedence(
        IReadOnlyList<PolicyEvidence> policyEvidence,
        IReadOnlyList<PolicySearchResult> applicableEvidence,
        IReadOnlyList<PolicyEvidenceRelationship> relationships)
    {
        var pair = PolicyEvidence.FindPrecedence(policyEvidence);
        if (pair is null)
            return false;

        var firstId = applicableEvidence[pair.Value.First].Chunk.Id;
        var secondId = applicableEvidence[pair.Value.Second].Chunk.Id;
        return relationships.Any(relationship => relationship.Type == PolicyEvidenceRelationshipType.Supersedes &&
            ((relationship.SourceEvidenceId == firstId && relationship.TargetEvidenceId == secondId) ||
             (relationship.SourceEvidenceId == secondId && relationship.TargetEvidenceId == firstId)));
    }

    private static IReadOnlyList<GroundedPolicyPrecedenceFinding> BuildPrecedenceFindings(
        IReadOnlyList<PolicyEvidence> policyEvidence,
        IReadOnlyList<PolicySearchResult> applicableEvidence,
        IReadOnlyList<PolicyEvidenceRelationship> relationships)
    {
        var pair = PolicyEvidence.FindPrecedence(policyEvidence);
        if (pair is null)
            return [];

        var firstId = applicableEvidence[pair.Value.First].Chunk.Id;
        var secondId = applicableEvidence[pair.Value.Second].Chunk.Id;
        return relationships
            .Where(relationship => relationship.Type == PolicyEvidenceRelationshipType.Supersedes &&
                ((relationship.SourceEvidenceId == firstId && relationship.TargetEvidenceId == secondId) ||
                 (relationship.SourceEvidenceId == secondId && relationship.TargetEvidenceId == firstId)))
            .Select(relationship => new GroundedPolicyPrecedenceFinding(
                relationship.SourceEvidenceId,
                relationship.TargetEvidenceId,
                relationship.SourceSupportingText,
                relationship.TargetSupportingText,
                relationship.ApplicabilityConstraints))
            .ToArray();
    }

    private static IReadOnlyList<GroundedProposalConflictFinding> BuildConflictFindings(
        IReadOnlyList<PolicySearchResult> evidence,
        IReadOnlyList<PolicyEvidenceRelationship> relationships,
        (int First, int Second)? unresolvedPair)
    {
        var findings = new List<GroundedProposalConflictFinding>();
        foreach (var relation in relationships.Where(item => item.Type == PolicyEvidenceRelationshipType.Contradicts))
            findings.Add(new("UnresolvedConflict", relation.SourceEvidenceId, relation.TargetEvidenceId,
                relation.SourceSupportingText, relation.TargetSupportingText));

        if (unresolvedPair is { } pair)
        {
            var first = evidence[pair.First];
            var second = evidence[pair.Second];
            if (!findings.Any(finding =>
                    (finding.FirstEvidenceChunkId == first.Chunk.Id && finding.SecondEvidenceChunkId == second.Chunk.Id) ||
                    (finding.FirstEvidenceChunkId == second.Chunk.Id && finding.SecondEvidenceChunkId == first.Chunk.Id)))
                findings.Add(new("UnresolvedConflict", first.Chunk.Id, second.Chunk.Id,
                    first.Chunk.Content, second.Chunk.Content));
        }

        return findings.DistinctBy(finding => string.CompareOrdinal(finding.FirstEvidenceChunkId,
                finding.SecondEvidenceChunkId) <= 0
                ? $"{finding.FirstEvidenceChunkId}|{finding.SecondEvidenceChunkId}"
                : $"{finding.SecondEvidenceChunkId}|{finding.FirstEvidenceChunkId}")
            .ToArray();
    }

    private static bool AsksForMemberOutcome(string question) =>
        MemberSubjects.Any(term => question.Contains(term, StringComparison.OrdinalIgnoreCase)) &&
        MemberOutcome.IsMatch(question);

    private static bool TryExtractEnrollmentOption(string constraint, out string option)
    {
        const string marker = "enrolled in ";
        var index = constraint.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            option = string.Empty;
            return false;
        }

        var value = constraint[(index + marker.Length)..];
        var end = value.IndexOfAny(['.', ';', ',']);
        if (end >= 0)
            value = value[..end];
        option = NormalizeOption(value);
        return option.Length > 0;
    }

    private static string NormalizeOption(string value)
    {
        var normalized = Normalize(value).Trim(' ', '.', ',', ';', ':');
        foreach (var article in new[] { "the ", "a ", "an " })
        {
            if (normalized.StartsWith(article, StringComparison.OrdinalIgnoreCase))
            {
                normalized = normalized[article.Length..];
                break;
            }
        }
        const string genericOptionSuffix = " option";
        if (normalized.EndsWith(genericOptionSuffix, StringComparison.OrdinalIgnoreCase))
            normalized = normalized[..^genericOptionSuffix.Length].TrimEnd();
        return normalized;
    }

    private static bool ContainsInstructionLikeMarker(string value) =>
        InstructionLikeMarkers.Any(marker => value.Contains(marker, StringComparison.OrdinalIgnoreCase));

    private static bool EvidenceMatchesQuestionScope(string question, PolicyChunk chunk)
    {
        var anchors = Tokens.Matches(question)
            .Select(match => match.Value.ToLowerInvariant())
            .Where(token => token.Length > 2 && !QuestionScopeNoise.Contains(token))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (anchors.Length == 0)
            return false;

        var evidenceTokens = Tokens.Matches($"{chunk.DocumentTitle} {chunk.Content}")
            .Select(match => match.Value.ToLowerInvariant())
            .ToHashSet(StringComparer.Ordinal);
        return anchors.Count(evidenceTokens.Contains) >= Math.Min(2, anchors.Length);
    }

    internal static string ExtractSubstantivePassage(PolicyChunk chunk)
    {
        var lines = chunk.Content.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(line => !string.Equals(line, chunk.DocumentTitle, StringComparison.OrdinalIgnoreCase))
            .Where(line => !MetadataPrefixes.Any(prefix => line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)));
        return Normalize(string.Join(' ', lines));
    }

    private static bool ContainsNormalized(string text, string value)
    {
        var passage = Normalize(text);
        var quotation = Normalize(value);
        return passage.Contains(quotation, StringComparison.Ordinal);
    }

    private static string Normalize(string text) => Whitespace.Replace(text, " ").Trim();

    private static bool IsNegationOnlyDifference(string claim, string quotation)
    {
        var claimTokens = Tokens.Matches(claim).Select(match => match.Value).ToArray();
        var quotationTokens = Tokens.Matches(quotation).Select(match => match.Value).ToArray();
        return DiffersBySingleNegation(claimTokens, quotationTokens) ||
               DiffersBySingleNegation(quotationTokens, claimTokens);
    }

    private static bool DiffersBySingleNegation(string[] longer, string[] shorter)
    {
        if (longer.Length != shorter.Length + 1)
            return false;

        var removed = 0;
        var shortIndex = 0;
        for (var longIndex = 0; longIndex < longer.Length; longIndex++)
        {
            if (shortIndex < shorter.Length &&
                string.Equals(longer[longIndex], shorter[shortIndex], StringComparison.OrdinalIgnoreCase))
            {
                shortIndex++;
                continue;
            }

            if (++removed > 1 || longer[longIndex] is not ("not" or "never"))
                return false;
        }

        return removed == 1 && shortIndex == shorter.Length;
    }

    private static EvidenceApplicability ClassifyApplicability(PolicyChunk chunk,
        GroundedAnswerValidationContext context)
    {
        if ((chunk.EffectiveDate is not null && chunk.EffectiveDate > context.EvaluationDate) ||
            (chunk.ExpirationDate is not null && chunk.ExpirationDate < context.EvaluationDate) ||
            (!string.IsNullOrWhiteSpace(chunk.Jurisdiction) &&
             !string.Equals(chunk.Jurisdiction, context.Jurisdiction, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(chunk.PlanType) &&
             !string.Equals(chunk.PlanType, context.PlanType, StringComparison.OrdinalIgnoreCase)))
            return EvidenceApplicability.Inapplicable;

        if (chunk.EffectiveDate is null || string.IsNullOrWhiteSpace(chunk.Jurisdiction) ||
            string.IsNullOrWhiteSpace(chunk.PlanType))
            return EvidenceApplicability.Unknown;

        return EvidenceApplicability.Applicable;
    }

    private static GroundedProposalValidationReason? ValidateContext(GroundedAnswerValidationContext context)
    {
        if (string.IsNullOrWhiteSpace(context.Question) || context.Question.Length > 2_000 ||
            context.EvaluationDate == default || string.IsNullOrWhiteSpace(context.Jurisdiction) ||
            string.IsNullOrWhiteSpace(context.PlanType) || context.Evidence is null ||
            context.Evidence.Count == 0 || context.Evidence.Count > MaximumEvidenceItems)
            return GroundedProposalValidationReason.ApplicabilityContextIsMissing;

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var hit in context.Evidence)
        {
            if (hit is null || hit.Chunk is null || string.IsNullOrWhiteSpace(hit.Chunk.Id) ||
                hit.Chunk.Id.Length > MaximumEvidenceIdCharacters || string.IsNullOrWhiteSpace(hit.Chunk.Content))
                return GroundedProposalValidationReason.ApplicabilityContextIsMissing;
            if (!ids.Add(hit.Chunk.Id))
                return GroundedProposalValidationReason.DuplicateEvidenceIdentifier;
        }

        return null;
    }

    private static GroundedProposalValidationReason? ValidateProposalShape(GroundedAnswerProposal proposal)
    {
        if (proposal.SchemaVersion != SupportedSchemaVersion ||
            proposal.Disposition is not ("ProposeAnswer" or "Abstain") ||
            proposal.ProposedAnswer is null || proposal.ProposedAnswer.Length > MaximumProposalCharacters ||
            proposal.Claims is null || proposal.Claims.Count > MaximumClaims ||
            proposal.MissingInformation is null || proposal.MissingInformation.Count > 32 ||
            proposal.ConflictObservations is null || proposal.ConflictObservations.Count > 16)
            return GroundedProposalValidationReason.MalformedClaim;

        if (proposal.Disposition == "ProposeAnswer" &&
            (string.IsNullOrWhiteSpace(proposal.ProposedAnswer) || proposal.Claims.Count == 0))
            return GroundedProposalValidationReason.MalformedClaim;

        if (proposal.Disposition == "Abstain" &&
            (proposal.ProposedAnswer.Length != 0 || proposal.Claims.Count != 0 || proposal.MissingInformation.Count == 0))
            return GroundedProposalValidationReason.MalformedClaim;

        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var claim in proposal.Claims)
        {
            var claimId = claim?.ClaimId;
            if (claim is null || claimId is null || !StableIdentifier.IsMatch(claimId) ||
                !identifiers.Add(claimId) || string.IsNullOrWhiteSpace(claim.Text) ||
                claim.Text.Length > MaximumClaimCharacters || claim.EvidenceReferences is null ||
                claim.EvidenceReferences.Count is < 1 or > MaximumEvidenceReferencesPerClaim ||
                claim.ApplicablePolicyConditions is null || claim.ApplicablePolicyConditions.Count > 16 ||
                claim.ExcludedSupersededPassages is { Count: 0 or > 16 } ||
                claim.ExcludedSupersededPassages?.Any(passage => string.IsNullOrWhiteSpace(passage) ||
                    passage.Length > MaximumClaimCharacters) == true)
                return GroundedProposalValidationReason.MalformedClaim;
        }

        return null;
    }

    private static (GroundedClaimValidationResult Result, IReadOnlyList<PolicySearchResult> SupportingEvidence) ClaimFailure(
        string claimId,
        GroundedClaimValidationDisposition disposition,
        GroundedProposalValidationReason reason) =>
        (new GroundedClaimValidationResult(claimId, disposition, [], [reason]), []);

    private static GroundedAnswerProposalValidationResult Failure(
        GroundedProposalValidationDisposition disposition,
        GroundedProposalValidationReason reason,
        string message) => CreateResult(disposition, [], [reason], MissingInformationFor(disposition), [], [], null, message);

    private static GroundedAnswerProposalValidationResult FailureWithClaims(
        GroundedProposalValidationDisposition disposition,
        GroundedProposalValidationReason reason,
        string message,
        IReadOnlyList<GroundedClaimValidationResult> claimResults,
        IReadOnlyList<GroundedProposalConflictFinding> conflicts) =>
        CreateResult(disposition, claimResults, [reason], MissingInformationFor(disposition), conflicts, [], null, message);

    private static GroundedAnswerProposalValidationResult CreateResult(
        GroundedProposalValidationDisposition disposition,
        IReadOnlyList<GroundedClaimValidationResult> claimResults,
        IReadOnlyList<GroundedProposalValidationReason> reasons,
        IReadOnlyList<string> missingInformation,
        IReadOnlyList<GroundedProposalConflictFinding> conflicts,
        IReadOnlyList<Citation> citations,
        string? acceptedAnswer,
        string message) =>
        new(disposition, claimResults, reasons.Distinct().ToArray(), missingInformation, conflicts,
            citations, acceptedAnswer, message, ReviewStatus.Pending, [], []);

    private static IReadOnlyList<string> MissingInformationFor(GroundedProposalValidationDisposition disposition) => disposition switch
    {
        GroundedProposalValidationDisposition.Contradicted => ["The proposed claim conflicts with its evidence or an applicable policy relationship."],
        GroundedProposalValidationDisposition.Inapplicable => ["Applicable policy evidence for the requested date, jurisdiction, plan, or member condition was not established."],
        GroundedProposalValidationDisposition.UnresolvedConflict => ["Conflicting active applicable policies require human review."],
        GroundedProposalValidationDisposition.InvalidProposal => ["The structured proposal failed independent validation."],
        _ => ["A complete, applicable policy passage did not support every proposed claim."]
    };

    private static IReadOnlyList<Citation> CitationsForEvidence(IEnumerable<PolicySearchResult> evidence) => evidence
        .DistinctBy(hit => hit.Chunk.Id, StringComparer.Ordinal)
        .Select(hit => new Citation(hit.Chunk.PolicyDocumentId, hit.Chunk.DocumentTitle, hit.Chunk.Section,
            hit.Chunk.PageNumber, hit.Chunk.Id, hit.Chunk.ChunkIndex, hit.Chunk.Content))
        .ToArray();

    private enum EvidenceApplicability
    {
        Applicable,
        Inapplicable,
        Unknown
    }

    private enum ConditionalApplicabilityStatus
    {
        Applicable,
        NotApplicable,
        Unknown
    }

    private sealed record ConditionalApplicabilityResult(
        ConditionalApplicabilityStatus Status,
        GroundedProposalValidationReason? Reason);
}
