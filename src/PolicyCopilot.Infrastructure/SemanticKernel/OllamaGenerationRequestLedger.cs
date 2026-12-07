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
    private static readonly TimeSpan[] AtomicReplaceRetryDelays =
        [TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(40), TimeSpan.FromMilliseconds(80), TimeSpan.FromMilliseconds(160)];

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly object _gate = new();
    private readonly string _path;
    private readonly string _planSha256;
    private readonly string _modelName;
    private readonly string _modelDigest;
    private readonly string _runId;
    private readonly string _schema;
    private readonly List<RequestRecord> _requests = [];
    private bool _persistenceFailed;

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

        var reservationPath = _path + ".writing";
        if (File.Exists(_path) || File.Exists(reservationPath))
            throw new InvalidOperationException("An existing or interrupted request ledger prevents replay; do not retry this pilot.");

        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        try
        {
            using (var reservation = new FileStream(reservationPath, FileMode.CreateNew, FileAccess.Write,
                       FileShare.None, 1, FileOptions.WriteThrough))
                reservation.Flush(flushToDisk: true);

            Persist(createOnly: true);
            File.Delete(reservationPath);
        }
        catch (IOException exception) when (File.Exists(_path) || File.Exists(reservationPath))
        {
            throw new InvalidOperationException(
                "An existing or interrupted request ledger reservation prevents replay; do not retry this pilot.", exception);
        }
    }

    public OllamaRequestReservation Begin(string caseId, string requestJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caseId);
        ArgumentNullException.ThrowIfNull(requestJson);
        lock (_gate)
        {
            ThrowIfPersistenceFailed();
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
            ThrowIfPersistenceFailed();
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
            ThrowIfPersistenceFailed();
            var request = _requests.Single(item => item.RequestId == requestId);
            request.PipelineResult = JsonSerializer.SerializeToElement(pipelineResult, pipelineResult.GetType());
            Persist();
        }
    }

    private void Persist(bool createOnly = false)
    {
        var temporaryPath = Path.Combine(Path.GetDirectoryName(_path)!,
            Path.GetFileName(_path) + ".writing-" + Guid.NewGuid().ToString("N"));
        try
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
            var bytes = new UTF8Encoding(false).GetBytes(JsonSerializer.Serialize(snapshot, JsonOptions));
            using (var temporary = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write,
                       FileShare.None, 4096, FileOptions.WriteThrough))
            {
                temporary.Write(bytes);
                temporary.Flush(flushToDisk: true);
            }

            if (createOnly)
                File.Move(temporaryPath, _path);
            else
                ReplaceCommittedSnapshot(temporaryPath, bytes);
        }
        catch
        {
            _persistenceFailed = true;
            throw;
        }
    }

    private void ReplaceCommittedSnapshot(string temporaryPath, byte[] expectedSnapshot)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                File.Replace(temporaryPath, _path, destinationBackupFileName: null);
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (CommittedSnapshotMatches(expectedSnapshot))
                    return;
                if (attempt >= AtomicReplaceRetryDelays.Length)
                    throw;

                Thread.Sleep(AtomicReplaceRetryDelays[attempt]);
            }
        }
    }

    private bool CommittedSnapshotMatches(byte[] expectedSnapshot)
    {
        try
        {
            return File.Exists(_path) && File.ReadAllBytes(_path).AsSpan().SequenceEqual(expectedSnapshot);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private void ThrowIfPersistenceFailed()
    {
        if (_persistenceFailed)
            throw new InvalidOperationException(
                "Request ledger persistence failed; the ledger is unusable and no further request may be reserved.");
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
