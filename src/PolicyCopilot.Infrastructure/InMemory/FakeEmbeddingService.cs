using PolicyCopilot.Application.Interfaces;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class FakeEmbeddingService : IEmbeddingService
{
    public Task<IReadOnlyList<float>> GenerateEmbeddingAsync(string text, CancellationToken cancellationToken)
    {
        var hash = text.GetHashCode(StringComparison.Ordinal);
        IReadOnlyList<float> vector =
        [
            hash % 101,
            hash % 79,
            hash % 67,
            hash % 53,
            hash % 47
        ];

        return Task.FromResult(vector);
    }
}
