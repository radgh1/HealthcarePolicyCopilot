using PolicyCopilot.Application.Interfaces;

namespace PolicyCopilot.Infrastructure.InMemory;

public sealed class FakeDocumentStorage : IDocumentStorage
{
    public Task<Uri> UploadAsync(string fileName, string contentType, Stream content, CancellationToken cancellationToken)
    {
        var uri = new Uri($"https://local.storage/policies/{Guid.NewGuid():N}/{Uri.EscapeDataString(fileName)}");
        return Task.FromResult(uri);
    }
}
