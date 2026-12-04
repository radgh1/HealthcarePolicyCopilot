using PolicyCopilot.Application.Models;

namespace PolicyCopilot.Application.Validation;

/// <summary>
/// Builds application-owned extractive proposal records from validated current-request evidence selections.
/// No answer text or policy facts are accepted from the model selection response.
/// </summary>
public static class GroundedAnswerProposalComposer
{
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
}
