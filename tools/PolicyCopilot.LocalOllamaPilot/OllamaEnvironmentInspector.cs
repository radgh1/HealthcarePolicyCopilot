using System.Net.Http.Json;
using System.Text.Json;
using PolicyCopilot.Infrastructure.SemanticKernel;

namespace PolicyCopilot.LocalOllamaPilot;

internal static class OllamaEnvironmentInspector
{
    private const int MaximumMetadataResponseBytes = 4 * 1024 * 1024;

    public static async Task<OllamaEnvironmentSnapshot> InspectAsync(Uri endpoint, PilotModel expected,
        CancellationToken cancellationToken)
    {
        using var client = OllamaLocalChatCompletionService.CreateLoopbackApiClient(endpoint);
        using var versionJson = await GetJsonAsync(client, "api/version", cancellationToken);
        var version = RequiredString(versionJson.RootElement, "version");
        if (!Version.TryParse(version, out var parsedVersion) || parsedVersion < new Version(0, 5, 0))
            throw new InvalidOperationException("The installed Ollama runtime predates native JSON-schema structured output support.");

        using var tagsJson = await GetJsonAsync(client, "api/tags", cancellationToken);
        if (!tagsJson.RootElement.TryGetProperty("models", out var models) || models.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("The local Ollama model inventory is missing or malformed.");
        var model = models.EnumerateArray().SingleOrDefault(item =>
            string.Equals(OptionalString(item, "name"), expected.Name, StringComparison.Ordinal));
        if (model.ValueKind == JsonValueKind.Undefined)
            throw new InvalidOperationException($"The explicitly selected model '{expected.Name}' is not present in the local inventory.");

        var digest = RequiredString(model, "digest");
        var size = RequiredInt64(model, "size");
        var details = model.GetProperty("details");
        var format = RequiredString(details, "format");
        var family = RequiredString(details, "family");
        var parameterSize = RequiredString(details, "parameter_size");
        var quantization = RequiredString(details, "quantization_level");
        var capabilities = model.TryGetProperty("capabilities", out var values) && values.ValueKind == JsonValueKind.Array
            ? values.EnumerateArray().Select(value => value.GetString() ?? string.Empty).ToArray()
            : [];

        if (!string.Equals(digest, expected.ManifestDigest, StringComparison.OrdinalIgnoreCase) ||
            size != expected.SizeBytes || !string.Equals(format, expected.Format, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(family, expected.Family, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(parameterSize, expected.ParameterSize, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(quantization, expected.QuantizationLevel, StringComparison.OrdinalIgnoreCase) ||
            !capabilities.Contains("completion", StringComparer.Ordinal) ||
            expected.Name.Contains("-cloud", StringComparison.OrdinalIgnoreCase) ||
            expected.Name.Contains(":cloud", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The installed local model identity or capabilities differ from the approved pilot plan.");

        using var showResponse = await client.PostAsJsonAsync("api/show",
            new { model = expected.Name, verbose = false }, cancellationToken);
        var showJsonText = await ReadBoundedAsync(showResponse, cancellationToken);
        showResponse.EnsureSuccessStatusCode();
        using var showJson = JsonDocument.Parse(showJsonText);
        if (!showJson.RootElement.TryGetProperty("model_info", out var modelInfo) || modelInfo.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("Ollama did not report local model context metadata.");

        var contextEntries = modelInfo.EnumerateObject()
            .Where(property => property.Name.EndsWith(".context_length", StringComparison.Ordinal))
            .ToArray();
        if (contextEntries.Length != 1 || !contextEntries[0].Value.TryGetInt32(out var contextLength) ||
            contextLength != expected.ContextLengthTokens)
            throw new InvalidOperationException("The selected model context length is missing, ambiguous, or different from the approved plan.");

        if (!string.Equals(version, expected.OllamaVersion, StringComparison.Ordinal))
            throw new InvalidOperationException("The Ollama runtime version changed after the pre-inference environment review.");

        return new OllamaEnvironmentSnapshot(version, endpoint.AbsoluteUri, expected.Name, digest, size,
            format, family, parameterSize, quantization, contextLength, capabilities, true);
    }

    private static async Task<JsonDocument> GetJsonAsync(HttpClient client, string relativePath,
        CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(relativePath, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        var json = await ReadBoundedAsync(response, cancellationToken);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(json);
    }

    private static async Task<string> ReadBoundedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var output = new MemoryStream();
        var buffer = new byte[8_192];
        while (true)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken);
            if (read == 0)
                break;
            if (output.Length + read > MaximumMetadataResponseBytes)
                throw new InvalidOperationException("Ollama metadata exceeded the bounded preflight response size.");
            output.Write(buffer, 0, read);
        }
        return System.Text.Encoding.UTF8.GetString(output.ToArray());
    }

    private static string RequiredString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!
            : throw new InvalidOperationException($"Ollama metadata field '{name}' is missing.");

    private static string? OptionalString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static long RequiredInt64(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.TryGetInt64(out var result)
            ? result
            : throw new InvalidOperationException($"Ollama metadata field '{name}' is missing or invalid.");
}
