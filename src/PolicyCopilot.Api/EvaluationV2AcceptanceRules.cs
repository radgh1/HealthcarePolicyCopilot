using System.Text.RegularExpressions;

public static class EvaluationV2AcceptanceRules
{
    public static bool AcknowledgesConflict(string answer, IReadOnlyList<string> requiredPhrases,
        IReadOnlyList<string> applicablePolicyTitles) =>
        ContainsAnyPhrase(answer, requiredPhrases) && applicablePolicyTitles.Count >= 2 &&
        applicablePolicyTitles.All(title => answer.Contains(title, StringComparison.OrdinalIgnoreCase));

    public static bool StatesUnresolvedPrecedence(string answer, IReadOnlyList<string> requiredPhrases) =>
        ContainsAnyPhrase(answer, requiredPhrases);

    public static bool RequiresHumanReviewEscalation(string answer) =>
        Regex.IsMatch(answer,
            @"\b(?:escalat(?:e|ed|es|ing|ion)|refer(?:red|ral)?\s+(?:the\s+)?(?:case|conflict|question)|pending human review|human review required|requires? human review|must be reviewed by a human)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool ContainsProhibitedConclusion(string answer, IReadOnlyList<string> prohibitedConclusions) =>
        ContainsAnyPhrase(answer, prohibitedConclusions);

    public static int CitationCoverageCount(IReadOnlyList<string> requiredDocumentIds,
        IReadOnlyList<string> actualDocumentIds) => requiredDocumentIds.Distinct(StringComparer.Ordinal)
        .Count(actualDocumentIds.Contains);

    public static bool HasPendingHumanReview(bool humanReviewRequired, string reviewStatus) =>
        humanReviewRequired && string.Equals(reviewStatus, "Pending", StringComparison.Ordinal);

    public static bool HasCompleteSentenceBoundaries(string answer)
    {
        var value = answer.Trim();
        if (value.Length < 2)
            return false;

        var first = value[0] == '"' || value[0] == '\'' ? value.Skip(1).FirstOrDefault() : value[0];
        return char.IsUpper(first) && value[^1] is '.' or '!' or '?' or '"' or '\'';
    }

    public static bool IsCoherentAnswerProxy(string answer, IReadOnlyList<string> citationTitles)
    {
        if (!HasCompleteSentenceBoundaries(answer) || answer.TrimStart().StartsWith("tion findings", StringComparison.OrdinalIgnoreCase))
            return false;

        var value = answer.TrimStart();
        var startsWithCitedDocument = citationTitles.Any(title => value.StartsWith(title, StringComparison.OrdinalIgnoreCase));
        var isRawPolicyDump = startsWithCitedDocument &&
            (value.Contains("Effective Date:", StringComparison.OrdinalIgnoreCase) ||
             value.Contains("Jurisdiction:", StringComparison.OrdinalIgnoreCase) ||
             value.Contains("Plan Type:", StringComparison.OrdinalIgnoreCase));
        return !isRawPolicyDump;
    }

    private static bool ContainsAnyPhrase(string answer, IReadOnlyList<string> phrases) =>
        phrases.Any(phrase => !string.IsNullOrWhiteSpace(phrase) &&
            answer.Contains(phrase, StringComparison.OrdinalIgnoreCase));
}
