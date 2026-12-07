using System.Net.Http.Json;
using System.Text.Json;

namespace PolicyCopilot.Web.Services;

public interface IPolicyCopilotApiClient
{
    Task<ApiResult<JsonElement>> HealthAsync(CancellationToken ct = default);
    Task<ApiResult<DashboardSummary>> DashboardAsync(CancellationToken ct = default);
    Task<ApiResult<DocumentItem[]>> DocumentsAsync(CancellationToken ct = default);
    Task<ApiResult<JsonElement>> DocumentAsync(Guid id, CancellationToken ct = default);
    Task<ApiResult<UploadResult>> UploadAsync(Stream file, string fileName, string title, string jurisdiction, string planType, DateOnly? effective, DateOnly? expiration, string correlationId, CancellationToken ct = default, bool syntheticForDevelopment = false);
    Task<ApiResult<QuestionResponse>> AskAsync(AskRequest request, CancellationToken ct = default);
    Task<ApiResult<JsonElement>> QuestionAsync(Guid id, CancellationToken ct = default);
    Task<ApiResult<ReviewItem[]>> ReviewsAsync(CancellationToken ct = default);
    Task<ApiResult<ReviewItem>> ReviewAsync(Guid id, CancellationToken ct = default);
    Task<ApiResult<ReviewItem>> DecideAsync(Guid id, bool approve, ReviewDecision decision, CancellationToken ct = default);
    Task<ApiResult<TraceSummary[]>> TracesAsync(CancellationToken ct = default);
    Task<ApiResult<JsonElement>> TraceAsync(Guid id, CancellationToken ct = default);
    Task<ApiResult<EvaluationEnvelope>> EvaluationsAsync(CancellationToken ct = default);
    Task<ApiResult<EvaluationExecutionEnvelope>> RunEvaluationsAsync(CancellationToken ct = default);
    Task<ApiResult<EvaluationResultCase>> RunEvaluationAsync(string id, CancellationToken ct = default);
    Task<ApiResult<SystemStatus>> SystemStatusAsync(CancellationToken ct = default);
}

public sealed class PolicyCopilotApiClient(HttpClient http) : IPolicyCopilotApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public Task<ApiResult<JsonElement>> HealthAsync(CancellationToken ct = default) => Get<JsonElement>("/api/health", ct);
    public Task<ApiResult<DashboardSummary>> DashboardAsync(CancellationToken ct = default) => Get<DashboardSummary>("/api/dashboard", ct);
    public Task<ApiResult<DocumentItem[]>> DocumentsAsync(CancellationToken ct = default) => Get<DocumentItem[]>("/api/documents", ct);
    public Task<ApiResult<JsonElement>> DocumentAsync(Guid id, CancellationToken ct = default) => Get<JsonElement>($"/api/documents/{id}", ct);
    public Task<ApiResult<JsonElement>> QuestionAsync(Guid id, CancellationToken ct = default) => Get<JsonElement>($"/api/questions/{id}", ct);
    public Task<ApiResult<ReviewItem[]>> ReviewsAsync(CancellationToken ct = default) => Get<ReviewItem[]>("/api/reviews", ct);
    public Task<ApiResult<ReviewItem>> ReviewAsync(Guid id, CancellationToken ct = default) => Get<ReviewItem>($"/api/reviews/{id}", ct);
    public Task<ApiResult<TraceSummary[]>> TracesAsync(CancellationToken ct = default) => Get<TraceSummary[]>("/api/traces", ct);
    public Task<ApiResult<JsonElement>> TraceAsync(Guid id, CancellationToken ct = default) => Get<JsonElement>($"/api/traces/{id}", ct);
    public Task<ApiResult<EvaluationEnvelope>> EvaluationsAsync(CancellationToken ct = default) => Get<EvaluationEnvelope>("/api/evaluations", ct);
    public Task<ApiResult<EvaluationExecutionEnvelope>> RunEvaluationsAsync(CancellationToken ct = default) =>
        Send<EvaluationExecutionEnvelope>(new(HttpMethod.Post, "/api/evaluations/run"), ct);
    public Task<ApiResult<EvaluationResultCase>> RunEvaluationAsync(string id, CancellationToken ct = default) =>
        Send<EvaluationResultCase>(new(HttpMethod.Post, $"/api/evaluations/{Uri.EscapeDataString(id)}/run"), ct);
    public Task<ApiResult<SystemStatus>> SystemStatusAsync(CancellationToken ct = default) => Get<SystemStatus>("/api/system/status", ct);

    public async Task<ApiResult<UploadResult>> UploadAsync(Stream file, string fileName, string title, string jurisdiction,
        string planType, DateOnly? effective, DateOnly? expiration, string correlationId,
        CancellationToken ct = default, bool syntheticForDevelopment = false)
    {
        using var form = new MultipartFormDataContent(); using var content = new StreamContent(file);
        content.Headers.ContentType = new("text/plain"); form.Add(content, "file", fileName); form.Add(new StringContent(title), "title");
        form.Add(new StringContent(jurisdiction), "jurisdiction"); form.Add(new StringContent(planType), "planType");
        if (effective is not null) form.Add(new StringContent(effective.Value.ToString("O")), "effectiveDate");
        if (expiration is not null) form.Add(new StringContent(expiration.Value.ToString("O")), "expirationDate");
        if (syntheticForDevelopment) form.Add(new StringContent("true"), "syntheticForDevelopment");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/documents") { Content = form };
        request.Headers.Add("X-Correlation-ID", correlationId); return await Send<UploadResult>(request, ct);
    }
    public async Task<ApiResult<QuestionResponse>> AskAsync(AskRequest request, CancellationToken ct = default) =>
        await Send<QuestionResponse>(new(HttpMethod.Post, "/api/questions") { Content = JsonContent.Create(request) }, ct);
    public async Task<ApiResult<ReviewItem>> DecideAsync(Guid id, bool approve, ReviewDecision decision, CancellationToken ct = default) =>
        await Send<ReviewItem>(new(HttpMethod.Post, $"/api/reviews/{id}/{(approve ? "approve" : "reject")}") { Content = JsonContent.Create(decision) }, ct);
    private async Task<ApiResult<T>> Get<T>(string uri, CancellationToken ct) => await Send<T>(new(HttpMethod.Get, uri), ct);
    private async Task<ApiResult<T>> Send<T>(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            using var response = await http.SendAsync(request, ct); var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode) return ApiResult<T>.Failure(ReadError(body, response.ReasonPhrase));
            var value = JsonSerializer.Deserialize<T>(body, JsonOptions);
            return value is null ? ApiResult<T>.Failure("The API returned an empty or invalid response.") : ApiResult<T>.Success(value);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return ApiResult<T>.Failure("The API request timed out."); }
        catch (HttpRequestException ex) { return ApiResult<T>.Failure($"The API is unavailable: {ex.Message}"); }
        catch (JsonException) { return ApiResult<T>.Failure("The API returned data that could not be read."); }
    }
    private static string ReadError(string body, string? fallback)
    { try { var json = JsonDocument.Parse(body); return json.RootElement.TryGetProperty("title", out var title) ? title.GetString() ?? fallback ?? "Request failed." : fallback ?? "Request failed."; } catch (JsonException) { return fallback ?? "Request failed."; } }
}
