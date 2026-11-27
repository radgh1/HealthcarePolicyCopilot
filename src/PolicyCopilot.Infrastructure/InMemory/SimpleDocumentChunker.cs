using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed partial class SimpleDocumentChunker : IDocumentChunker
{
    private readonly LocalRagOptions _options;

    public SimpleDocumentChunker(IOptions<LocalRagOptions> options) => _options = options.Value;

    public IReadOnlyList<PolicyChunk> Chunk(Guid policyDocumentId, string documentTitle, string text,
        string jurisdiction, string planType, DateOnly? effectiveDate, DateOnly? expirationDate)
    {
        var target = _options.TargetChunkCharacters;
        if (target <= 0)
            throw new ArgumentOutOfRangeException(nameof(LocalRagOptions.TargetChunkCharacters));

        const string separator = "\n\n";
        var normalized = WhitespaceWithinLines().Replace(text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim(), " ");
        normalized = ParagraphBreak().Replace(normalized, separator);
        var overlapLimit = Math.Clamp(_options.ChunkOverlapCharacters, 0, target - 1);
        var contents = new List<string>();
        var position = 0;
        var paragraphEnd = 0;
        var nextParagraphEnd = 0;

        while (position < normalized.Length)
        {
            var firstText = position;
            while (firstText < normalized.Length && char.IsWhiteSpace(normalized[firstText]))
                firstText++;
            if (firstText == normalized.Length)
                break;

            // Reserve enough space for the leading separator and at least one new text character.
            if (overlapLimit == 0 || firstText - position >= target)
                position = firstText;

            var previous = contents.Count == 0 ? string.Empty : contents[^1];
            var overlap = Math.Min(Math.Min(overlapLimit, previous.Length), target - (firstText - position) - 1);
            var limit = position + Math.Min(target - overlap, normalized.Length - position);

            if (firstText >= paragraphEnd)
            {
                paragraphEnd = nextParagraphEnd > firstText
                    ? nextParagraphEnd
                    : FindParagraphEnd(normalized, firstText, separator);
                nextParagraphEnd = paragraphEnd;
            }

            int end;
            if (paragraphEnd > limit)
            {
                end = FindSplit(normalized, firstText, limit);
            }
            else
            {
                // Append another paragraph only when its separator and all its text fit.
                while (paragraphEnd < normalized.Length)
                {
                    if (nextParagraphEnd == paragraphEnd)
                        nextParagraphEnd = FindParagraphEnd(normalized, paragraphEnd + separator.Length, separator);
                    if (nextParagraphEnd > limit)
                        break;
                    paragraphEnd = nextParagraphEnd;
                }
                end = paragraphEnd;
            }

            var freshText = normalized[position..end];
            var content = overlapLimit == 0 ? freshText.TrimEnd() : previous[(previous.Length - overlap)..] + freshText;
            contents.Add(content);
            position = end;
        }

        return contents.Select((content, index) => new PolicyChunk(
            $"{policyDocumentId:N}-{index:D4}", policyDocumentId, documentTitle, content,
            DetectSection(content, index), 1, index, effectiveDate, expirationDate,
            jurisdiction, planType)).ToList();
    }

    private static int FindParagraphEnd(string text, int start, string separator)
    {
        var boundary = text.IndexOf(separator, start, StringComparison.Ordinal);
        return boundary < 0 ? text.Length : boundary;
    }

    private static int FindSplit(string text, int start, int limit)
    {
        var earliest = start + (limit - start) / 2;
        for (var index = limit - 1; index >= earliest; index--)
        {
            if (text[index] is '.' or ';')
                return index + 1;
            if (char.IsWhiteSpace(text[index]))
                return index;
        }

        return limit;
    }

    private static string DetectSection(string content, int index)
    {
        var firstLine = content.Split('\n', 2)[0].Trim().TrimEnd(':');
        return firstLine.Length is > 0 and <= 100 ? firstLine : $"Section {index + 1}";
    }

    [GeneratedRegex("[ \\t]+", RegexOptions.Compiled)] private static partial Regex WhitespaceWithinLines();
    [GeneratedRegex("\\n\\s*\\n+", RegexOptions.Compiled)] private static partial Regex ParagraphBreak();
}
