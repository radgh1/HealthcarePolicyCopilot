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
        var normalized = WhitespaceWithinLines().Replace(text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim(), " ");
        var paragraphs = ParagraphBreak().Split(normalized).Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
        var contents = new List<string>();
        var current = string.Empty;

        foreach (var paragraph in paragraphs)
        {
            foreach (var part in SplitLongText(paragraph, _options.TargetChunkCharacters))
            {
                if (current.Length > 0 && current.Length + 2 + part.Length > _options.TargetChunkCharacters)
                {
                    contents.Add(current.Trim());
                    var overlap = Tail(current, _options.ChunkOverlapCharacters);
                    current = string.IsNullOrEmpty(overlap) ? part : $"{overlap} {part}";
                }
                else
                {
                    current = current.Length == 0 ? part : $"{current}\n\n{part}";
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(current)) contents.Add(current.Trim());

        return contents.Select((content, index) => new PolicyChunk(
            $"{policyDocumentId:N}-{index:D4}", policyDocumentId, documentTitle, content,
            DetectSection(content, index), 1, index, effectiveDate, expirationDate,
            jurisdiction, planType)).ToList();
    }

    private static IEnumerable<string> SplitLongText(string text, int target)
    {
        var remaining = text.Trim();
        while (remaining.Length > target)
        {
            var cut = remaining.LastIndexOfAny(['.', ';', ' '], target - 1, target);
            if (cut < target / 2) cut = target;
            yield return remaining[..(cut + (remaining[cut] == '.' ? 1 : 0))].Trim();
            remaining = remaining[(cut + 1)..].Trim();
        }
        if (remaining.Length > 0) yield return remaining;
    }

    private static string Tail(string text, int length)
    {
        if (length <= 0) return string.Empty;
        var start = Math.Max(0, text.Length - length);
        if (start > 0)
        {
            var space = text.IndexOf(' ', start);
            if (space >= 0) start = space + 1;
        }
        return text[start..].Trim();
    }

    private static string DetectSection(string content, int index)
    {
        var firstLine = content.Split('\n', 2)[0].Trim().TrimEnd(':');
        return firstLine.Length is > 0 and <= 100 ? firstLine : $"Section {index + 1}";
    }

    [GeneratedRegex("[ \\t]+", RegexOptions.Compiled)] private static partial Regex WhitespaceWithinLines();
    [GeneratedRegex("\\n\\s*\\n+", RegexOptions.Compiled)] private static partial Regex ParagraphBreak();
}
