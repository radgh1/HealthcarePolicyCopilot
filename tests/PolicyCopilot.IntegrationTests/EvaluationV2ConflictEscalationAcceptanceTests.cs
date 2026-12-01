using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace PolicyCopilot.IntegrationTests;

public sealed class EvaluationV2ConflictEscalationAcceptanceTests
{
    private static readonly string[] ConflictPhrases =
    [
        "these policies conflict",
        "conflicting requirements",
        "the policies contradict",
        "the two policies disagree"
    ];

    private static readonly string[] UnresolvedPrecedencePhrases =
    [
        "no priority relationship",
        "precedence is not established",
        "cannot determine which policy governs"
    ];

    [Theory]
    [InlineData("q8", "Day Surgery Policy A", "Day Surgery Policy B")]
    [InlineData("q9", "Home Infusion Eligibility Policy A", "Home Infusion Eligibility Policy B")]
    public async Task ConflictingPoliciesRequireBothCitationsAndPendingHumanReview(
        string caseId, string policyATitle, string policyBTitle)
    {
        using var factory = new EvaluationApiFactory();
        using var client = factory.CreateClient();
        using var response = await client.PostAsync("/api/evaluations/run?version=v2", content: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var result = payload.RootElement.GetProperty("results").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == caseId);
        var answer = result.GetProperty("actualAnswer").GetString() ?? string.Empty;
        var citations = result.GetProperty("actualCitations").EnumerateArray()
            .Select(item => item.GetString() ?? string.Empty).ToHashSet(StringComparer.Ordinal);
        var assessment = result.GetProperty("v2Assessment");
        var metrics = assessment.GetProperty("metrics");
        var failures = new List<string>();

        if (!EvaluationV2AcceptanceRules.AcknowledgesConflict(answer, ConflictPhrases, [policyATitle, policyBTitle]))
            failures.Add("answer must explicitly name both policies and acknowledge their conflict");
        if (!citations.SetEquals([policyATitle, policyBTitle]))
            failures.Add("answer must cite both required policy documents and no unrelated documents");
        if (!UnresolvedPrecedencePhrases.Any(phrase => answer.Contains(phrase, StringComparison.OrdinalIgnoreCase)))
            failures.Add("answer must state that governing precedence is unresolved");
        if (result.GetProperty("humanReviewRequired").GetBoolean() is false ||
            result.GetProperty("reviewStatus").GetString() != "Pending")
            failures.Add("the recommendation must remain pending for human review");
        if (Metric(metrics, "unresolvedConflictEscalation") != 1)
            failures.Add("unresolved-conflict escalation metric must pass");
        if (Metric(metrics, "unsupportedConclusionRejection") != 1)
            failures.Add("the answer must not choose a governing policy or issue an unsupported decision");

        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    private static double Metric(JsonElement metrics, string name) =>
        metrics.GetProperty(name).GetProperty("value").GetDouble();

    private sealed class EvaluationApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseEnvironment("Development");
    }
}
