using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace PolicyCopilot.IntegrationTests;

public sealed class ApiWorkflowTests : IClassFixture<ApiFactory>
{
    private readonly HttpClient _client;

    public ApiWorkflowTests(ApiFactory factory) => _client = factory.CreateClient();

    [Fact]
    public async Task EveryEndpoint_SupportsTheCompleteLocalWorkflow()
    {
        // GET / and GET /api/health
        (await _client.GetAsync("/")).StatusCode.Should().Be(HttpStatusCode.OK);
        var health = await _client.GetFromJsonAsync<JsonElement>("/api/health");
        health.GetProperty("status").GetString().Should().Be("ok");

        // Swagger UI and its generated contract
        (await _client.GetAsync("/swagger/index.html")).StatusCode.Should().Be(HttpStatusCode.OK);
        var swagger = await _client.GetStringAsync("/swagger/v1/swagger.json");
        swagger.Should().Contain("Upload and index a plain-text policy")
            .And.Contain("Does this policy require conservative treatment before an MRI can be authorized?")
            .And.Contain("Approve a pending recommendation")
            .And.Contain("Reject a pending recommendation")
            .And.Contain("\"format\": \"binary\"")
            .And.NotContain("\"required\": [\n            \"request\"");

        // POST /api/documents and GET /api/documents
        var uploaded = await UploadPolicy();
        uploaded.ChunkCount.Should().BeGreaterThan(0);
        uploaded.CorrelationId.Should().Be("integration-upload");
        var documents = await _client.GetFromJsonAsync<JsonElement[]>("/api/documents");
        documents.Should().Contain(x => x.GetProperty("id").GetGuid() == uploaded.DocumentId);

        // POST /api/questions and GET /api/questions/{id}
        var answer = await Ask("What conservative treatment is required before MRI?", "integration-answer");
        answer.SufficientEvidence.Should().BeTrue();
        answer.Citations.Should().NotBeEmpty();
        answer.CorrelationId.Should().Be("integration-answer");
        answer.ReviewId.Should().BeNull();
        var savedAnswer = await _client.GetFromJsonAsync<JsonElement>($"/api/questions/{answer.QuestionId}");
        savedAnswer.GetProperty("response").GetProperty("questionId").GetGuid().Should().Be(answer.QuestionId);
        (await _client.GetAsync($"/api/questions/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var refusal = await Ask("What transplant lodging benefit is available?", "integration-refusal");
        refusal.SufficientEvidence.Should().BeFalse();
        refusal.Citations.Should().BeEmpty();

        // GET /api/reviews, GET /api/reviews/{id}, POST approve, and immutability
        var approvalCandidate = await Ask("Should MRI authorization be approved?", "integration-review-approve");
        approvalCandidate.ReviewId.Should().NotBeNull();
        var reviews = await _client.GetFromJsonAsync<JsonElement[]>("/api/reviews");
        reviews.Should().Contain(x => x.GetProperty("id").GetGuid() == approvalCandidate.ReviewId);
        var pending = await _client.GetAsync($"/api/reviews/{approvalCandidate.ReviewId}");
        pending.StatusCode.Should().Be(HttpStatusCode.OK);

        var approved = await _client.PostAsJsonAsync($"/api/reviews/{approvalCandidate.ReviewId}/approve", new
        {
            reviewerId = "reviewer-1",
            reviewerRole = "Reviewer",
            comments = "Approved after human review.",
            correlationId = "integration-approval"
        });
        approved.StatusCode.Should().Be(HttpStatusCode.OK);
        (await approved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reviewStatus").GetInt32().Should().Be(1);

        var secondDecision = await _client.PostAsJsonAsync($"/api/reviews/{approvalCandidate.ReviewId}/reject", new
        {
            reviewerId = "administrator-1",
            reviewerRole = "Administrator",
            comments = "Cannot reverse a decision.",
            correlationId = "integration-second-decision"
        });
        secondDecision.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // POST /api/reviews/{id}/reject and invalid reviewer role
        var rejectionCandidate = await Ask("Should MRI coverage be denied?", "integration-review-reject");
        var invalidReviewer = await _client.PostAsJsonAsync($"/api/reviews/{rejectionCandidate.ReviewId}/reject", new
        {
            reviewerId = "model-service",
            reviewerRole = "AI",
            comments = (string?)null,
            correlationId = "integration-invalid-reviewer"
        });
        invalidReviewer.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var rejected = await _client.PostAsJsonAsync($"/api/reviews/{rejectionCandidate.ReviewId}/reject", new
        {
            reviewerId = "administrator-1",
            reviewerRole = "Administrator",
            comments = "Rejected after human review.",
            correlationId = "integration-rejection"
        });
        rejected.StatusCode.Should().Be(HttpStatusCode.OK);
        (await rejected.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reviewStatus").GetInt32().Should().Be(2);
        (await _client.GetAsync($"/api/reviews/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // UI read models: dashboard, traces, evaluations, and safe system status.
        (await _client.GetAsync("/api/dashboard")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _client.GetAsync("/api/traces")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _client.GetAsync($"/api/traces/{answer.QuestionId}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _client.GetAsync("/api/evaluations")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _client.PostAsync("/api/evaluations/run", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var system = await _client.GetStringAsync("/api/system/status");
        system.Should().NotContain("connectionString").And.NotContain("apiKey").And.NotContain("secret");
    }

    [Fact]
    public async Task DocumentUpload_RejectsMissingUnsupportedAndEmptyFilesWithBadRequest()
    {
        using var missingFile = new MultipartFormDataContent { { new StringContent("Missing"), "Title" } };
        (await _client.PostAsync("/api/documents", missingFile)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        foreach (var item in new[]
                 {
                     (Name: "bad.pdf", ContentType: "application/pdf", Bytes: Array.Empty<byte>()),
                     (Name: "empty.txt", ContentType: "text/plain", Bytes: Array.Empty<byte>())
                 })
        {
            using var form = new MultipartFormDataContent();
            var content = new ByteArrayContent(item.Bytes);
            content.Headers.ContentType = new(item.ContentType);
            form.Add(content, "File", item.Name);
            form.Add(new StringContent("Bad"), "Title");
            (await _client.PostAsync("/api/documents", form)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
    }

    private async Task<UploadResponse> UploadPolicy()
    {
        const string text = "Coverage Criteria\n\nSix weeks of conservative treatment are required before MRI authorization.\n\nRequired Documentation\n\nSubmit therapy records.";
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(text));
        file.Headers.ContentType = new("text/plain");
        form.Add(file, "File", "mri.txt");
        form.Add(new StringContent("MRI Policy"), "Title");
        form.Add(new StringContent("GA"), "Jurisdiction");
        form.Add(new StringContent("Commercial"), "PlanType");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/documents") { Content = form };
        request.Headers.Add("X-Correlation-ID", "integration-upload");
        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<UploadResponse>())!;
    }

    private async Task<QuestionDto> Ask(string question, string? correlation)
    {
        var response = await _client.PostAsJsonAsync("/api/questions", new
        {
            question,
            userId = "demo",
            correlationId = correlation,
            jurisdiction = "GA",
            planType = "Commercial"
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<QuestionDto>())!;
    }

    private sealed record UploadResponse(Guid DocumentId, string Status, int ChunkCount, string CorrelationId);
    private sealed record QuestionDto(Guid QuestionId, string Answer, bool SufficientEvidence, string Confidence,
        CitationDto[] Citations, Guid? ReviewId, string CorrelationId);
    private sealed record CitationDto(string ChunkId);
}

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseEnvironment("Development");
}
