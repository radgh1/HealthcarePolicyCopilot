using PolicyCopilot.Application.Models;
using System.Text.RegularExpressions;

namespace PolicyCopilot.Application.Validation;

/// <summary>
/// Builds application-owned extractive proposal records from validated current-request evidence selections.
/// No answer text or policy facts are accepted from the model selection response.
/// </summary>
public static class GroundedAnswerProposalComposer
{
    private static readonly Regex SentenceBoundary = new(@"(?<=[.!?])\s+", RegexOptions.CultureInvariant);

    public static GroundedAnswerProposal ComposeFromEvidenceSelection(
        IReadOnlyList<PolicySearchResult> selectedEvidence)
    {
        ArgumentNullException.ThrowIfNull(selectedEvidence);
        if (selectedEvidence.Count == 0)
        {
            return new GroundedAnswerProposal(
                "hcp-grounded-answer-proposal-v1",
                "Abstain",
                string.Empty,
                [],
                ["The evidence selection did not establish a supported answer."],
                []);
        }

        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var claims = new List<GroundedAnswerClaimProposal>(selectedEvidence.Count);
        foreach (var hit in selectedEvidence)
        {
            if (hit?.Chunk is null || string.IsNullOrWhiteSpace(hit.Chunk.Id) ||
                string.IsNullOrWhiteSpace(hit.Chunk.Content) || !seenIds.Add(hit.Chunk.Id))
                throw new ArgumentException("Selected evidence must contain unique, complete current-request chunks.", nameof(selectedEvidence));

            var passage = GroundedAnswerProposalValidator.ExtractSubstantivePassage(hit.Chunk);
            if (string.IsNullOrWhiteSpace(passage))
                throw new ArgumentException("Selected evidence has no substantive policy passage.", nameof(selectedEvidence));

            claims.Add(new GroundedAnswerClaimProposal(
                $"selection-{claims.Count + 1}",
                passage,
                [new GroundedAnswerEvidenceReference(hit.Chunk.Id, hit.Chunk.Content)],
                []));
        }

        return new GroundedAnswerProposal(
            "hcp-grounded-answer-proposal-v1",
            "ProposeAnswer",
            string.Join(" ", claims.Select(claim => claim.Text)),
            claims,
            [],
            []);
    }

    /// <summary>
    /// Composes all selected evidence except exact superseded sentences independently established by the
    /// question-scoped resolver. Every other sentence from the selected base passage remains in the claim.
    /// </summary>
    public static GroundedAnswerProposal ComposeFromResolvedEvidence(
        IReadOnlyList<PolicySearchResult> selectedEvidence,
        IReadOnlyDictionary<string, IReadOnlyList<string>> excludedSupersededPassages)
    {
        ArgumentNullException.ThrowIfNull(selectedEvidence);
        ArgumentNullException.ThrowIfNull(excludedSupersededPassages);

        var original = ComposeFromEvidenceSelection(selectedEvidence);
        if (original.Claims.Count == 0 || excludedSupersededPassages.Count == 0)
            return original;

        var resolvedClaims = new List<GroundedAnswerClaimProposal>(original.Claims.Count);
        foreach (var claim in original.Claims)
        {
            var chunkId = claim.EvidenceReferences[0].ChunkId;
            if (!excludedSupersededPassages.TryGetValue(chunkId, out var excluded) || excluded.Count == 0)
            {
                resolvedClaims.Add(claim);
                continue;
            }

            var segments = SentenceBoundary.Split(claim.Text).Where(segment => !string.IsNullOrWhiteSpace(segment)).ToList();
            foreach (var passage in excluded)
            {
                var matching = segments.FindIndex(segment => Normalize(segment) == Normalize(passage));
                if (matching < 0 || segments.FindLastIndex(segment => Normalize(segment) == Normalize(passage)) != matching)
                    throw new InvalidOperationException("The precedence resolver returned a passage that is not one exact sentence in the selected evidence.");
                segments.RemoveAt(matching);
            }

            if (segments.Count == 0)
                continue;

            resolvedClaims.Add(claim with
            {
                Text = string.Join(" ", segments),
                ExcludedSupersededPassages = excluded.ToArray()
            });
        }

        if (resolvedClaims.Count == 0)
            return new GroundedAnswerProposal(
                original.SchemaVersion,
                "Abstain",
                string.Empty,
                [],
                ["No operative requirement remained after question-scoped policy resolution."],
                []);

        return original with
        {
            ProposedAnswer = string.Join(" ", resolvedClaims.Select(claim => claim.Text)),
            Claims = resolvedClaims
        };
    }

    private static string Normalize(string text) => Regex.Replace(text, @"\s+", " ", RegexOptions.CultureInvariant).Trim();
}
