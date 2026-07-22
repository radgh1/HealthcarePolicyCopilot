using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.Interfaces;

public interface IDocumentChunker
{
    IReadOnlyList<PolicyChunk> Chunk(
        Guid policyDocumentId,
        string documentTitle,
        string text,
        string jurisdiction,
        string planType,
        DateOnly? effectiveDate,
        DateOnly? expirationDate);
}
