namespace PolicyCopilot.Domain.Models;

public sealed record Citation(
    Guid PolicyDocumentId,
    string DocumentTitle,
    string Section,
    int PageNumber,
    string ChunkId,
    int ChunkIndex,
    string QuotedText);
