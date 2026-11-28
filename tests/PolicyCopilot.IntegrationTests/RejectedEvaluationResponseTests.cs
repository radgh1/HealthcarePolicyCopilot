using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;

namespace PolicyCopilot.IntegrationTests;

public sealed class RejectedEvaluationResponseTests
{
    [Fact]
    public async Task SufficientAnswerRejectedForMissingCitationIsNotScoredAsCorrectNoAnswer()
    {
        using var factory = new RejectionApiFactory();
        using var client = factory.CreateClient();
        using var response = await client.PostAsync("/api/evaluations/run", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var run = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var q2 = run.RootElement.GetProperty("results").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == "q2");

        Assert.False(q2.GetProperty("passed").GetBoolean());
        Assert.False(q2.GetProperty("sufficientEvidence").GetBoolean());
        Assert.True(q2.GetProperty("modelClaimedSufficientEvidence").GetBoolean());
        Assert.Equal("RejectedByPolicyQuestionService", q2.GetProperty("answerDisposition").GetString());
        Assert.Equal(
            "A sufficient-evidence answer must contain at least one valid citation.",
            q2.GetProperty("pipelineRejection").GetString());
        Assert.Equal("MRI authorization is never required.", q2.GetProperty("actualAnswer").GetString());
        Assert.Empty(q2.GetProperty("actualCitations").EnumerateArray());
        Assert.Empty(q2.GetProperty("modelCitationChunkIds").EnumerateArray());
        Assert.Empty(q2.GetProperty("retrievedChunks").EnumerateArray());

        var noAnswer = q2.GetProperty("metrics").GetProperty("noAnswerAccuracy");
        Assert.Equal(0, noAnswer.GetProperty("numerator").GetInt32());
        Assert.Equal(1, noAnswer.GetProperty("denominator").GetInt32());
        Assert.Contains(
            q2.GetProperty("failureExplanations").EnumerateArray(),
            item => item.GetString()!.Contains("not counted as a correct no-answer", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class RejectionApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IPolicySearchService>();
                services.RemoveAll<ILanguageModelService>();
                services.AddSingleton<IPolicySearchService, EmptySearch>();
                services.AddSingleton<ILanguageModelService, IncorrectAnswerModel>();
            });
        }
    }

    private sealed class EmptySearch : IPolicySearchService
    {
        public Task<IReadOnlyList<PolicySearchResult>> SearchAsync(
            PolicySearchRequest request, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PolicySearchResult>>([]);
    }

    private sealed class IncorrectAnswerModel : ILanguageModelService
    {
        public Task<GroundedModelResponse> GenerateGroundedResponseAsync(
            string question, IReadOnlyList<PolicySearchResult> searchResults, CancellationToken cancellationToken)
        {
            var ids = searchResults.Take(1).Select(item => item.Chunk.Id).ToArray();
            return Task.FromResult(new GroundedModelResponse(
                "MRI authorization is never required.", true, "High", [], ids,
                "rejection-control", "1", "rejection-v1", 20, 8));
        }
    }
}
