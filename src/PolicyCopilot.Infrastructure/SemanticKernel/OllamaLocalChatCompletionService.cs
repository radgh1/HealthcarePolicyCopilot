using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace PolicyCopilot.Infrastructure.SemanticKernel;

public sealed record OllamaLocalChatCompletionOptions(
    Uri Endpoint,
    string ModelName,
    string ExpectedModelDigest,
    int ContextSizeLimitTokens,
    int MaximumOutputTokens,
    int RequestTimeoutSeconds = OllamaGenerationRequestLedger.MaximumRequestSeconds);

/// <summary>
/// Bounded local Ollama adapter. It is constructed directly by an isolated authorized pilot and is not
/// registered in the ordinary HCP API or deterministic evaluation host.
/// </summary>
public sealed class OllamaLocalChatCompletionService : IChatCompletionService, IDisposable
{
    public const int MaximumRequestBytes = 65_536;
    public const int MaximumResponseBytes = 131_072;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly OllamaLocalChatCompletionOptions _options;
    private readonly IOllamaGenerationRequestLedger _ledger;
    private readonly HttpClient _httpClient;
    private readonly IReadOnlyDictionary<string, object?> _attributes;

    public OllamaLocalChatCompletionService(OllamaLocalChatCompletionOptions options,
        IOllamaGenerationRequestLedger ledger, HttpMessageHandler? handlerForTests = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(ledger);
        ValidateOptions(options);
        _options = options with { Endpoint = NormalizeEndpoint(options.Endpoint) };
        _ledger = ledger;
        _httpClient = new HttpClient(handlerForTests ?? CreateSafeHandler(_options.Endpoint), disposeHandler: true)
        {
            BaseAddress = _options.Endpoint,
            Timeout = Timeout.InfiniteTimeSpan
        };
        _attributes = new Dictionary<string, object?>
        {
            ["provider"] = "OllamaLocal",
            ["endpoint"] = _options.Endpoint.AbsoluteUri,
            ["model_id"] = _options.ModelName,
            ["model_digest_configured"] = _options.ExpectedModelDigest,
            ["cryptographic_execution_binding"] = "Unavailable"
        };
    }

    public IReadOnlyDictionary<string, object?> Attributes => _attributes;

    public async Task<IReadOnlyList<ChatMessageContent>> GetChatMessageContentsAsync(ChatHistory chatHistory,
        PromptExecutionSettings? executionSettings = null, Kernel? kernel = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chatHistory);
        cancellationToken.ThrowIfCancellationRequested();

        var settings = ValidateExecutionSettings(executionSettings);
        var messages = SerializeHistory(chatHistory);
        var request = new OllamaChatRequest
        {
            Model = _options.ModelName,
            Messages = messages,
            Stream = false,
            Think = false,
            Format = settings.Format,
            Options = new OllamaGenerationOptions
            {
                NumContext = _options.ContextSizeLimitTokens,
                NumPredict = _options.MaximumOutputTokens,
                Temperature = 0
            },
            KeepAlive = "30s"
        };
        var requestJson = JsonSerializer.Serialize(request, JsonOptions);
        var requestBytes = Encoding.UTF8.GetByteCount(requestJson);
        if (requestBytes > MaximumRequestBytes)
            throw new InvalidOperationException("The local Ollama request exceeds the bounded request-size limit.");

        var reservation = _ledger.Begin(settings.CaseId, requestJson);
        var timer = Stopwatch.StartNew();
        var state = "TransportFailed";
        string? responseJson = null;
        string? failureClass = null;
        string? failureMessage = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Min(
                _options.RequestTimeoutSeconds, reservation.Timeout.TotalSeconds)));
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, new Uri(_options.Endpoint, "api/chat"))
            {
                Content = new StringContent(requestJson, Encoding.UTF8, "application/json")
            };
            httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await _httpClient.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead,
                timeout.Token).ConfigureAwait(false);
            responseJson = await ReadBoundedResponseAsync(response.Content, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                state = (int)response.StatusCode is >= 300 and < 400
                    ? "RedirectRejected"
                    : "HttpFailure";
                failureClass = state;
                failureMessage = $"Ollama returned HTTP {(int)response.StatusCode}; no retry was attempted.";
                throw new OllamaLocalInferenceException(failureMessage);
            }

            OllamaChatResponse parsed;
            if (settings.EvidenceSelection && !IsExactEvidenceSelectionProviderMessage(responseJson))
            {
                state = "UnexpectedProviderCompletionContent";
                failureClass = state;
                failureMessage = "The provider returned extra message content or a tool call; the C187 request failed closed.";
                throw new OllamaLocalInferenceException(failureMessage);
            }
            try
            {
                parsed = JsonSerializer.Deserialize<OllamaChatResponse>(responseJson, JsonOptions)
                    ?? throw new JsonException("The response body was empty.");
            }
            catch (JsonException)
            {
                state = "MalformedProviderResponse";
                failureClass = state;
                failureMessage = "The local provider response was malformed; no retry was attempted.";
                throw new OllamaLocalInferenceException(failureMessage);
            }

            if (!string.Equals(parsed.Model, _options.ModelName, StringComparison.Ordinal) ||
                !string.Equals(parsed.Message?.Role, "assistant", StringComparison.Ordinal) ||
                parsed.Message?.Content is null)
            {
                state = "ProviderIdentityOrMessageRejected";
                failureClass = state;
                failureMessage = "The provider response identity or assistant message did not match the local request.";
                throw new OllamaLocalInferenceException(failureMessage);
            }

            if (!parsed.Done || string.Equals(parsed.DoneReason, "length", StringComparison.OrdinalIgnoreCase))
            {
                state = "IncompleteGeneration";
                failureClass = state;
                failureMessage = "The provider reported an incomplete or output-limited generation; it was not repaired or retried.";
                throw new OllamaIncompleteGenerationException(failureMessage);
            }

            if (settings.EvidenceSelection &&
                Encoding.UTF8.GetByteCount(parsed.Message.Content) > LocalPolicyEvidenceSelectionService.MaximumResponseBytes)
            {
                state = "OversizedEvidenceSelection";
                failureClass = state;
                failureMessage = "The C187 response exceeded the selection contract size limit and was not parsed or repaired.";
                throw new OllamaLocalInferenceException(failureMessage);
            }

            state = "CompletedResponse";
            return [CreateChatMessage(parsed, reservation.RequestId)];
        }
        catch (OperationCanceledException exception)
        {
            state = cancellationToken.IsCancellationRequested ? "CancelledOrAmbiguous" : "TimedOutOrAmbiguous";
            failureClass = state;
            failureMessage = cancellationToken.IsCancellationRequested
                ? "Cancellation reached the request; the generation count was consumed and the request was not retried."
                : "The bounded request timeout elapsed; the generation count was consumed and the request was not retried.";
            throw new OllamaLocalInferenceException(failureMessage, exception);
        }
        catch (Exception exception) when (state == "TransportFailed")
        {
            failureClass = exception.GetType().Name;
            failureMessage = "The local request failed after its authorization slot was reserved; no retry was attempted.";
            throw new OllamaLocalInferenceException(failureMessage, exception);
        }
        finally
        {
            timer.Stop();
            _ledger.Complete(reservation.RequestId, state, timer.Elapsed, responseJson, failureClass, failureMessage);
        }
    }

    public IAsyncEnumerable<StreamingChatMessageContent> GetStreamingChatMessageContentsAsync(ChatHistory chatHistory,
        PromptExecutionSettings? executionSettings = null, Kernel? kernel = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Streaming is disabled for the bounded C185 pilot.");

    public void Dispose() => _httpClient.Dispose();

    internal static SocketsHttpHandler CreateSafeHandler(Uri endpoint)
    {
        ValidateLoopbackEndpoint(endpoint);
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false,
            Credentials = null,
            PreAuthenticate = false,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30)
        };
    }

    public static HttpClient CreateLoopbackApiClient(Uri endpoint, TimeSpan? timeout = null) =>
        new(CreateSafeHandler(endpoint), disposeHandler: true)
        {
            BaseAddress = NormalizeEndpoint(endpoint),
            Timeout = timeout ?? TimeSpan.FromSeconds(10)
        };

    internal static void ValidateLoopbackEndpoint(Uri endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (!endpoint.IsAbsoluteUri || endpoint.Scheme != Uri.UriSchemeHttp ||
            !IPAddress.TryParse(endpoint.Host, out var address) || !IPAddress.IsLoopback(address) ||
            !string.IsNullOrEmpty(endpoint.UserInfo) || endpoint.AbsolutePath is not ("" or "/") ||
            !string.IsNullOrEmpty(endpoint.Query) || !string.IsNullOrEmpty(endpoint.Fragment))
            throw new ArgumentException("Ollama endpoint must be a literal HTTP loopback IP with no credentials, path, query, or fragment.", nameof(endpoint));
    }

    private static Uri NormalizeEndpoint(Uri endpoint)
    {
        ValidateLoopbackEndpoint(endpoint);
        return new Uri(endpoint.GetLeftPart(UriPartial.Authority) + "/", UriKind.Absolute);
    }

    private static void ValidateOptions(OllamaLocalChatCompletionOptions options)
    {
        ValidateLoopbackEndpoint(options.Endpoint);
        if (string.IsNullOrWhiteSpace(options.ModelName) || options.ModelName.Length > 128 ||
            options.ModelName.Contains("-cloud", StringComparison.OrdinalIgnoreCase) ||
            options.ModelName.Contains(":cloud", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("A local, non-cloud Ollama model name is required.", nameof(options));
        if (options.ExpectedModelDigest.Length != 64 || !options.ExpectedModelDigest.All(Uri.IsHexDigit))
            throw new ArgumentException("The expected local model manifest digest must be a SHA-256 hex digest.", nameof(options));
        if (options.ContextSizeLimitTokens is < 256 or > 131_072)
            throw new ArgumentOutOfRangeException(nameof(options), "Context limit is outside supported bounds.");
        if (options.MaximumOutputTokens is < 1 or > 2_048)
            throw new ArgumentOutOfRangeException(nameof(options), "C185 output limit cannot exceed 2,048 tokens.");
        if (options.RequestTimeoutSeconds is < 1 or > OllamaGenerationRequestLedger.MaximumRequestSeconds)
            throw new ArgumentOutOfRangeException(nameof(options), "C185 request timeout cannot exceed 300 seconds.");
    }

    private ExecutionSettings ValidateExecutionSettings(PromptExecutionSettings? settings)
    {
        if (settings is null || !string.Equals(settings.ModelId, _options.ModelName, StringComparison.Ordinal) ||
            settings.ExtensionData is null ||
            !settings.ExtensionData.TryGetValue("ollama_case_id", out var caseValue) || caseValue is not string caseId ||
            string.IsNullOrWhiteSpace(caseId) ||
            ReadInteger(settings.ExtensionData, "ollama_num_ctx") != _options.ContextSizeLimitTokens ||
            ReadInteger(settings.ExtensionData, "ollama_num_predict") != _options.MaximumOutputTokens ||
            ReadNumber(settings.ExtensionData, "ollama_temperature") != 0)
            throw new OllamaLocalInferenceException("The request is missing the explicit local-pilot settings or exceeds configured model bounds.");

        var hasContract = settings.ExtensionData.TryGetValue("ollama_contract_version", out var contractValue);
        var hasSchema = settings.ExtensionData.TryGetValue("ollama_format_schema_json", out var schemaValue);
        if (hasContract != hasSchema)
            throw new OllamaLocalInferenceException("The explicit local completion contract is incomplete.");
        if (!hasContract)
            return new ExecutionSettings(caseId, GroundedAnswerProposalJsonSchema.Value, false);

        if (contractValue is not string contract || contract != LocalPolicyEvidenceSelectionService.ContractVersion ||
            schemaValue is not string schemaJson || Encoding.UTF8.GetByteCount(schemaJson) > 8_192 ||
            _options.ContextSizeLimitTokens != 4_096 || _options.MaximumOutputTokens > 256)
            throw new OllamaLocalInferenceException("The explicit C187 evidence-selection contract or limits are invalid.");

        try
        {
            using var schema = JsonDocument.Parse(schemaJson);
            ValidateEvidenceSelectionSchema(schema.RootElement);
            return new ExecutionSettings(caseId, schema.RootElement.Clone(), true);
        }
        catch (JsonException exception)
        {
            throw new OllamaLocalInferenceException("The explicit C187 JSON schema is malformed.", exception);
        }
    }

    private static void ValidateEvidenceSelectionSchema(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object || !HasExactlyProperties(schema, "type", "properties", "required", "additionalProperties") ||
            schema.GetProperty("type").GetString() != "object" ||
            schema.GetProperty("additionalProperties").ValueKind != JsonValueKind.False ||
            !schema.GetProperty("required").EnumerateArray().Select(item => item.GetString())
                .SequenceEqual(["selectedEvidenceIds"], StringComparer.Ordinal))
            throw new OllamaLocalInferenceException("The C187 schema must require only selectedEvidenceIds and reject other properties.");

        var properties = schema.GetProperty("properties");
        if (properties.EnumerateObject().Count() != 1 || !properties.TryGetProperty("selectedEvidenceIds", out var ids) ||
            !HasExactlyProperties(ids, "type", "items") ||
            ids.GetProperty("type").GetString() != "array" ||
            !HasExactlyProperties(ids.GetProperty("items"), "type", "enum") ||
            ids.GetProperty("items").GetProperty("type").GetString() != "string")
            throw new OllamaLocalInferenceException("The C187 schema must expose only an array of evidence identifiers.");

        var allowedIds = ids.GetProperty("items").GetProperty("enum").EnumerateArray()
            .Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() : null).ToArray();
        if (allowedIds.Length is < 1 or > 20 || allowedIds.Any(string.IsNullOrWhiteSpace) ||
            allowedIds.Distinct(StringComparer.Ordinal).Count() != allowedIds.Length ||
            allowedIds.Where((id, index) => !string.Equals(id, $"E{index + 1}", StringComparison.Ordinal)).Any())
            throw new OllamaLocalInferenceException("The C187 schema evidence identifiers must be unique request-scoped E1–E20 values.");
    }

    private static bool HasExactlyProperties(JsonElement element, params string[] expected)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return false;
        var names = element.EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
        return names.Count == expected.Length && expected.All(names.Contains);
    }

    private static bool IsExactEvidenceSelectionProviderMessage(string responseJson)
    {
        try
        {
            using var document = JsonDocument.Parse(responseJson);
            if (!document.RootElement.TryGetProperty("message", out var message) ||
                message.ValueKind != JsonValueKind.Object)
                return false;
            var properties = message.EnumerateObject().ToArray();
            return properties.Length == 2 &&
                   properties.Any(property => property.NameEquals("role") && property.Value.ValueKind == JsonValueKind.String) &&
                   properties.Any(property => property.NameEquals("content") && property.Value.ValueKind == JsonValueKind.String);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static int ReadInteger(IDictionary<string, object> settings, string key)
    {
        if (!settings.TryGetValue(key, out var value))
            return -1;
        try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
        catch (Exception exception) when (exception is FormatException or InvalidCastException or OverflowException) { return -1; }
    }

    private static double ReadNumber(IDictionary<string, object> settings, string key)
    {
        if (!settings.TryGetValue(key, out var value))
            return double.NaN;
        try { return Convert.ToDouble(value, CultureInfo.InvariantCulture); }
        catch (Exception exception) when (exception is FormatException or InvalidCastException or OverflowException) { return double.NaN; }
    }

    private static List<OllamaChatMessage> SerializeHistory(ChatHistory history)
    {
        if (history.Count is < 1 or > 8)
            throw new OllamaLocalInferenceException("The chat history exceeds the pilot message-count bound.");

        var messages = new List<OllamaChatMessage>(history.Count);
        foreach (var message in history)
        {
            var role = message.Role.Label;
            if (role is not ("system" or "user" or "assistant") || string.IsNullOrWhiteSpace(message.Content))
                throw new OllamaLocalInferenceException("Only non-empty system, user, and assistant text messages are supported; tool messages are rejected.");
            var content = message.Content;
            if (Encoding.UTF8.GetByteCount(content!) > 32_768)
                throw new OllamaLocalInferenceException("A chat message exceeds the bounded message-size limit.");
            messages.Add(new(role, content!));
        }
        if (!messages.Any(message => message.Role == "user"))
            throw new OllamaLocalInferenceException("At least one user message is required.");
        return messages;
    }

    private static ChatMessageContent CreateChatMessage(OllamaChatResponse response, string requestId)
    {
        var providerMetadata = new OllamaProviderResponseMetadata(
            requestId,
            response.Model,
            response.PromptEvalCount,
            response.EvalCount,
            response.TotalDuration,
            response.LoadDuration,
            response.PromptEvalDuration,
            response.EvalDuration,
            response.DoneReason,
            response.CreatedAt);
        var metadata = new Dictionary<string, object?>
        {
            ["provider"] = "OllamaLocal",
            ["pilot_request_id"] = requestId,
            ["model"] = response.Model,
            ["done"] = response.Done
        };
        AddIfPresent(metadata, "prompt_eval_count", response.PromptEvalCount);
        AddIfPresent(metadata, "eval_count", response.EvalCount);
        AddIfPresent(metadata, "total_duration_ns", response.TotalDuration);
        AddIfPresent(metadata, "load_duration_ns", response.LoadDuration);
        AddIfPresent(metadata, "prompt_eval_duration_ns", response.PromptEvalDuration);
        AddIfPresent(metadata, "eval_duration_ns", response.EvalDuration);
        if (response.PromptEvalCount is not null && response.EvalCount is not null)
            metadata["token_usage_kind"] = "ProviderReported";

        return new ChatMessageContent(AuthorRole.Assistant, response.Message!.Content!, response.Model,
            providerMetadata, Encoding.UTF8, metadata);
    }

    private static void AddIfPresent(IDictionary<string, object?> metadata, string key, long? value)
    {
        if (value is not null)
            metadata[key] = value.Value;
    }

    private static async Task<string> ReadBoundedResponseAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var input = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var output = new MemoryStream();
        var buffer = new byte[8_192];
        while (true)
        {
            var read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0)
                break;
            if (output.Length + read > MaximumResponseBytes)
                throw new OllamaLocalInferenceException("The local provider response exceeded the bounded response-size limit.");
            output.Write(buffer, 0, read);
        }
        return Encoding.UTF8.GetString(output.ToArray());
    }

    private sealed record ExecutionSettings(string CaseId, JsonElement Format, bool EvidenceSelection);

    private sealed class OllamaChatRequest
    {
        public required string Model { get; init; }
        public required IReadOnlyList<OllamaChatMessage> Messages { get; init; }
        public bool Stream { get; init; }
        public bool Think { get; init; }
        public JsonElement Format { get; init; }
        public required OllamaGenerationOptions Options { get; init; }
        [JsonPropertyName("keep_alive")] public required string KeepAlive { get; init; }
    }

    private sealed record OllamaChatMessage(string Role, string Content);

    private sealed class OllamaGenerationOptions
    {
        [JsonPropertyName("num_ctx")] public int NumContext { get; init; }
        [JsonPropertyName("num_predict")] public int NumPredict { get; init; }
        [JsonPropertyName("temperature")] public double Temperature { get; init; }
    }

    private sealed class OllamaChatResponse
    {
        [JsonPropertyName("model")] public string? Model { get; init; }
        [JsonPropertyName("created_at")] public string? CreatedAt { get; init; }
        [JsonPropertyName("message")] public OllamaResponseMessage? Message { get; init; }
        [JsonPropertyName("done")] public bool Done { get; init; }
        [JsonPropertyName("done_reason")] public string? DoneReason { get; init; }
        [JsonPropertyName("total_duration")] public long? TotalDuration { get; init; }
        [JsonPropertyName("load_duration")] public long? LoadDuration { get; init; }
        [JsonPropertyName("prompt_eval_count")] public int? PromptEvalCount { get; init; }
        [JsonPropertyName("prompt_eval_duration")] public long? PromptEvalDuration { get; init; }
        [JsonPropertyName("eval_count")] public int? EvalCount { get; init; }
        [JsonPropertyName("eval_duration")] public long? EvalDuration { get; init; }
    }

    private sealed class OllamaResponseMessage
    {
        [JsonPropertyName("role")] public string? Role { get; init; }
        [JsonPropertyName("content")] public string? Content { get; init; }
    }
}

public sealed record OllamaProviderResponseMetadata(
    string PilotRequestId,
    string? Model,
    int? PromptEvalCount,
    int? EvalCount,
    long? TotalDurationNanoseconds,
    long? LoadDurationNanoseconds,
    long? PromptEvalDurationNanoseconds,
    long? EvalDurationNanoseconds,
    string? DoneReason,
    string? CreatedAt);

public sealed class OllamaLocalInferenceException(string message, Exception? innerException = null)
    : Exception(message, innerException);

public sealed class OllamaIncompleteGenerationException(string message)
    : Exception(message);
