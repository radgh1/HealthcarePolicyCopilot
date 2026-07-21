namespace PolicyCopilot.Application.Interfaces;

public interface IDocumentStorage
{
    Task<Uri> UploadAsync(string fileName, string contentType, Stream content, CancellationToken cancellationToken);
}
