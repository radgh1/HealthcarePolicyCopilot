using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.Models;

public sealed record PolicySearchResult(
    PolicyChunk Chunk,
    double Score,
    IReadOnlyList<string> MatchedTerms);
