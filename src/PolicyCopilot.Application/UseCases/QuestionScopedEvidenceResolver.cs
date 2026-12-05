using System.Text.RegularExpressions;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.Validation;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.UseCases;

/// <summary>
/// Converts independently validated, explicitly superseded target sentences to supporting-only context.
/// It never chooses authority from retrieval score or model ordering.
/// </summary>
public static class QuestionScopedEvidenceResolver
{
    private static readonly Regex SentenceBoundary = new(@"(?<=[.!?])\s+", RegexOptions.CultureInvariant);
    private static readonly HashSet<GroundedProposalValidationReason> UnsafeResolutionReasons =
    [
        GroundedProposalValidationReason.ConditionalMemberFactIsUnknown,
        GroundedProposalValidationReason.ConditionalMemberFactDoesNotApply,
        GroundedProposalValidationReason.ConditionalMemberFactIsContradictory,
        GroundedProposalValidationReason.EvidenceApplicabilityIsUnknown,
        GroundedProposalValidationReason.EvidenceIsOutsideRequestedScope,
        GroundedProposalValidationReason.UnresolvedApplicablePolicyConflict,
        GroundedProposalValidationReason.UnsupportedPolicyPrecedenceClaim
    ];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> ResolveSupersededPassages(
        IReadOnlyList<PolicySearchResult> selectedEvidence,
        GroundedAnswerProposalValidationResult independentPrecedenceAnalysis)
    {
        ArgumentNullException.ThrowIfNull(selectedEvidence);
        ArgumentNullException.ThrowIfNull(independentPrecedenceAnalysis);
        if (independentPrecedenceAnalysis.Disposition is not (
                GroundedProposalValidationDisposition.Insufficient or GroundedProposalValidationDisposition.Contradicted) ||
            independentPrecedenceAnalysis.PrecedenceFindings.Count == 0 ||
            independentPrecedenceAnalysis.Reasons.Any(reason =>
                UnsafeResolutionReasons.Contains(reason) &&
                reason != GroundedProposalValidationReason.UnsupportedPolicyPrecedenceClaim) ||
            independentPrecedenceAnalysis.Reasons.Any(reason =>
                reason is not (GroundedProposalValidationReason.UnsupportedPolicyPrecedenceClaim or
                    GroundedProposalValidationReason.RelatedPolicyEvidenceWasOmitted)))
            return new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        var byId = selectedEvidence.ToDictionary(hit => hit.Chunk.Id, StringComparer.Ordinal);
        var applicability = independentPrecedenceAnalysis.ApplicabilityFindings.ToDictionary(
            finding => finding.EvidenceChunkId, finding => finding.Applicability, StringComparer.Ordinal);
        var claimSupport = independentPrecedenceAnalysis.ClaimResults.ToDictionary(
            result => result.ClaimId, StringComparer.Ordinal);
        var targetClaimIds = independentPrecedenceAnalysis.PrecedenceFindings
            .Where(finding => byId.ContainsKey(finding.SupersededEvidenceChunkId))
            .Select(finding => $"selection-{IndexOf(selectedEvidence, finding.SupersededEvidenceChunkId) + 1}")
            .ToHashSet(StringComparer.Ordinal);

        // The independent validator may report the exact, known precedence defect on the
        // superseded claim itself. Permit only that claim-level finding to reach this
        // resolver; any other failed claim or reason remains fail-closed.
        if (independentPrecedenceAnalysis.ClaimResults.Any(result =>
                result.Disposition != GroundedClaimValidationDisposition.Supported &&
                (!targetClaimIds.Contains(result.ClaimId) ||
                 !result.Reasons.SequenceEqual([GroundedProposalValidationReason.UnsupportedPolicyPrecedenceClaim]))) ||
            independentPrecedenceAnalysis.Reasons.Contains(GroundedProposalValidationReason.UnsupportedPolicyPrecedenceClaim) &&
            !independentPrecedenceAnalysis.ClaimResults.Any(result =>
                targetClaimIds.Contains(result.ClaimId) &&
                result.Reasons.SequenceEqual([GroundedProposalValidationReason.UnsupportedPolicyPrecedenceClaim])))
            return new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        var exclusions = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        foreach (var finding in independentPrecedenceAnalysis.PrecedenceFindings)
        {
            if (!byId.TryGetValue(finding.SupersedingEvidenceChunkId, out var governing) ||
                !byId.TryGetValue(finding.SupersededEvidenceChunkId, out var superseded) ||
                !applicability.TryGetValue(governing.Chunk.Id, out var governingApplicability) ||
                governingApplicability != GroundedEvidenceApplicability.Applicable ||
                !applicability.TryGetValue(superseded.Chunk.Id, out var supersededApplicability) ||
                supersededApplicability != GroundedEvidenceApplicability.Applicable)
                continue;

            var governingIndex = IndexOf(selectedEvidence, governing.Chunk.Id);
            var supersededIndex = IndexOf(selectedEvidence, superseded.Chunk.Id);
            if (!claimSupport.TryGetValue($"selection-{governingIndex + 1}", out var governingClaim) ||
                governingClaim.Disposition != GroundedClaimValidationDisposition.Supported ||
                !claimSupport.TryGetValue($"selection-{supersededIndex + 1}", out var supersededClaim) ||
                supersededClaim.Disposition == GroundedClaimValidationDisposition.Supported ||
                !supersededClaim.Reasons.SequenceEqual([GroundedProposalValidationReason.UnsupportedPolicyPrecedenceClaim]))
                continue;

            var fullPassage = GroundedAnswerProposalValidator.ExtractSubstantivePassage(superseded.Chunk);
            var segments = SentenceBoundary.Split(fullPassage)
                .Where(segment => !string.IsNullOrWhiteSpace(segment)).ToArray();
            var matching = segments.Where(segment => Normalize(segment) == Normalize(finding.SupersededPassage)).ToArray();
            if (matching.Length != 1)
                continue;

            if (!exclusions.TryGetValue(superseded.Chunk.Id, out var passages))
                exclusions[superseded.Chunk.Id] = passages = [];
            if (!passages.Any(passage => Normalize(passage) == Normalize(finding.SupersededPassage)))
                passages.Add(finding.SupersededPassage);
        }

        return exclusions.ToDictionary(pair => pair.Key,
            pair => (IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()), StringComparer.Ordinal);
    }

    private static int IndexOf(IReadOnlyList<PolicySearchResult> evidence, string id)
    {
        for (var index = 0; index < evidence.Count; index++)
            if (string.Equals(evidence[index].Chunk.Id, id, StringComparison.Ordinal))
                return index;
        return -1;
    }

    private static string Normalize(string text) => Regex.Replace(text, @"\s+", " ", RegexOptions.CultureInvariant).Trim();
}
