using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PolicyCopilot.Infrastructure.SemanticKernel;

public interface IOllamaGenerationRequestLedger
{
    OllamaRequestReservation Begin(string caseId, string requestJson);

    void Complete(string requestId, string state, TimeSpan elapsed, string? providerResponseJson,
        string? failureClassification, string? failureMessage);

    void AttachPipelineResult(string requestId, object pipelineResult);
}

public sealed record OllamaRequestReservation(string RequestId, string CaseId, TimeSpan Timeout);

/// <summary>
/// Durable, non-resumable ledger for a bounded local-inference authorization. Each request is written
/// before POST /api/chat; an unfinished reservation prevents another attempt.
/// </summary>
public sealed class OllamaGenerationRequestLedger : IOllamaGenerationRequestLedger
{
    public const int MaximumRequests = 5;
    public const int MaximumRequestSeconds = 300;
    public const int MaximumAggregateSeconds = 1_200;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly object _gate = new();
    private readonly string _path;
    private readonly string _planSha256;
    private readonly string _modelName;
    private readonly string _modelDigest;
    private readonly string _runId;
    private readonly string _schema;
    private readonly List<RequestRecord> _requests = [];

    public int RequestCount
    {
        get { lock (_gate) return _requests.Count; }
    }

    public string? LastRequestId
    {
        get { lock (_gate) return _requests.LastOrDefault()?.RequestId; }
    }

    public double TotalElapsedMilliseconds
    {
        get { lock (_gate) return _requests.Sum(request => request.ElapsedMilliseconds); }
    }

    public OllamaGenerationRequestLedger(string path, string planSha256, string modelName, string modelDigest,
        string runId = "C185", string schema = "healthcarepolicycopilot.c185-ollama-request-ledger.v1")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(planSha256);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelName);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelDigest);
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        _path = Path.GetFullPath(path);
        _planSha256 = planSha256;
        _modelName = modelName;
        _modelDigest = modelDigest;
        _runId = runId;
        _schema = schema;

        if (File.Exists(_path) || File.Exists(_path + ".writing"))
            throw new InvalidOperationException("An existing or interrupted request ledger prevents replay; do not retry this pilot.");

        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        Persist();
    }

    public OllamaRequestReservation Begin(string caseId, string requestJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caseId);
        ArgumentNullException.ThrowIfNull(requestJson);
        lock (_gate)
        {
            if (_requests.Count >= MaximumRequests)
                throw new InvalidOperationException("The authorized five-generation-request limit has been reached.");
            if (_requests.Any(request => request.State == "InFlight"))
                throw new InvalidOperationException("An earlier request is ambiguous or unfinished; another request is prohibited.");
            if (_requests.Any(request => string.Equals(request.CaseId, caseId, StringComparison.Ordinal)))
                throw new InvalidOperationException("A case already consumed its single generation request; retries are prohibited.");

            var usedMilliseconds = _requests.Sum(request => request.ElapsedMilliseconds);
            var remainingSeconds = MaximumAggregateSeconds - usedMilliseconds / 1_000d;
            if (remainingSeconds <= 0)
                throw new InvalidOperationException("The authorized aggregate generation-duration limit has been reached.");

            var timeout = TimeSpan.FromSeconds(Math.Min(MaximumRequestSeconds, remainingSeconds));
            var request = new RequestRecord
            {
                RequestId = Guid.NewGuid().ToString("N"),
                CaseId = caseId,
                State = "InFlight",
                StartedAtUtc = DateTimeOffset.UtcNow,
                RequestJsonSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(requestJson))).ToLowerInvariant(),
                RequestJson = requestJson,
                TimeoutMilliseconds = timeout.TotalMilliseconds
            };
            _requests.Add(request);
            Persist();
            return new(request.RequestId, request.CaseId, timeout);
        }
    }

    public void Complete(string requestId, string state, TimeSpan elapsed, string? providerResponseJson,
        string? failureClassification, string? failureMessage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestId);
        ArgumentException.ThrowIfNullOrWhiteSpace(state);
        lock (_gate)
        {
            var request = _requests.Single(item => item.RequestId == requestId);
            if (request.State != "InFlight")
                throw new InvalidOperationException("The request ledger entry has already reached a terminal transport state.");

            request.State = state;
            request.CompletedAtUtc = DateTimeOffset.UtcNow;
            request.ElapsedMilliseconds = Math.Max(0, elapsed.TotalMilliseconds);
            request.ProviderResponseJson = providerResponseJson;
            request.FailureClassification = failureClassification;
            request.FailureMessage = failureMessage;
            Persist();
        }
    }

    public void AttachPipelineResult(string requestId, object pipelineResult)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestId);
        ArgumentNullException.ThrowIfNull(pipelineResult);
        lock (_gate)
        {
            var request = _requests.Single(item => item.RequestId == requestId);
            request.PipelineResult = JsonSerializer.SerializeToElement(pipelineResult, pipelineResult.GetType());
            Persist();
        }
    }

    private void Persist()
    {
        var snapshot = new LedgerSnapshot(
            _schema,
            _runId,
            _planSha256,
            _modelName,
            _modelDigest,
            MaximumRequests,
            MaximumRequestSeconds,
            MaximumAggregateSeconds,
            _requests);
        var temporaryPath = _path + ".writing";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(snapshot, JsonOptions), new UTF8Encoding(false));
        File.Move(temporaryPath, _path, overwrite: true);
    }

    private sealed record LedgerSnapshot(
        string Schema,
        string RunId,
        string PlanSha256,
        string ModelName,
        string ModelDigest,
        int MaximumRequests,
        int MaximumRequestSeconds,
        int MaximumAggregateSeconds,
        IReadOnlyList<RequestRecord> Requests);

    private sealed class RequestRecord
    {
        public required string RequestId { get; init; }
        public required string CaseId { get; init; }
        public required string State { get; set; }
        public required DateTimeOffset StartedAtUtc { get; init; }
        public DateTimeOffset? CompletedAtUtc { get; set; }
        public required string RequestJsonSha256 { get; init; }
        public required string RequestJson { get; init; }
        public double TimeoutMilliseconds { get; init; }
        public double ElapsedMilliseconds { get; set; }
        public string? ProviderResponseJson { get; set; }
        public string? FailureClassification { get; set; }
        public string? FailureMessage { get; set; }
        public JsonElement? PipelineResult { get; set; }
    }
}
