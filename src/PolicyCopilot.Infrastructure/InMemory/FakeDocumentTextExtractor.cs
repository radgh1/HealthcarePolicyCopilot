using PolicyCopilot.Application.Interfaces;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class FakeDocumentTextExtractor : IDocumentTextExtractor
{
    public async Task<string> ExtractTextAsync(Stream content, string contentType, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(content, leaveOpen: true);
        var text = await reader.ReadToEndAsync(cancellationToken);
        if (content.CanSeek)
        {
            content.Seek(0, SeekOrigin.Begin);
        }

        return text;
    }
}
