using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class FakeDocumentChunker : IDocumentChunker
{
    public IReadOnlyList<PolicyChunk> Chunk(
        Guid policyDocumentId,
        string text,
        string jurisdiction,
        string planType,
        DateOnly? effectiveDate,
        DateOnly? expirationDate)
    {
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        var paragraphs = normalized
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (paragraphs.Length == 0)
        {
            return new[]
            {
                new PolicyChunk(
                    $"{policyDocumentId:N}-0",
                    policyDocumentId,
                    "No extractable content",
                    "Section 1",
                    1,
                    0,
                    effectiveDate,
                    expirationDate,
                    jurisdiction,
                    planType)
            };
        }

        var chunks = new List<PolicyChunk>(paragraphs.Length);
        for (var i = 0; i < paragraphs.Length; i++)
        {
            chunks.Add(new PolicyChunk(
                $"{policyDocumentId:N}-{i}",
                policyDocumentId,
                paragraphs[i],
                $"Section {i + 1}",
                i + 1,
                i,
                effectiveDate,
                expirationDate,
                jurisdiction,
                planType));
        }

        return chunks;
    }
}
