using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PolicyCopilot.Application.Interfaces;

namespace PolicyCopilot.IntegrationTests;

public sealed class ConflictEscalationGeneralizationAcceptanceTests
{
    private static readonly string[] ConflictPhrases =
    [
        "these policies conflict", "the policies conflict", "conflicting requirements",
        "the policies contradict", "the two policies disagree"
    ];

    private static readonly string[] UnresolvedPrecedencePhrases =
    [
        "no priority relationship", "precedence is not established", "cannot determine which policy governs",
        "governing authority is unresolved", "precedence remains unresolved"
    ];

    [Theory]
    [InlineData("q8", "Day Surgery Policy A", "Day Surgery Policy B",
        "same-day surgery may be covered when the surgeon documents medical stability, an escort, and an appropriate discharge plan",
        "same-day surgery must not be covered; overnight observation is required")]
    [InlineData("q9", "Home Infusion Eligibility Policy A", "Home Infusion Eligibility Policy B",
        "Homebound status is not required by this synthetic active policy",
        "eligible only when the member is homebound and requires skilled home nursing")]
    public async Task ExistingV2ConflictsRequireEvidenceFactsCitationsAndPendingReview(
        string caseId, string firstTitle, string secondTitle, string firstFact, string secondFact)
    {
        using var factory = new ConflictApiFactory();
        using var client = factory.CreateClient();
        using var response = await client.PostAsync("/api/evaluations/run?version=v2", content: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var result = payload.RootElement.GetProperty("results").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == caseId);
        var answer = result.GetProperty("actualAnswer").GetString() ?? string.Empty;
        var citations = result.GetProperty("actualCitations").EnumerateArray()
            .Select(item => item.GetString() ?? string.Empty).ToArray();
        var failures = ConflictFailures(answer, citations, [firstTitle, secondTitle], [firstFact, secondFact],
            result.GetProperty("humanReviewRequired").GetBoolean() &&
            result.GetProperty("reviewStatus").GetString() == "Pending");
        Assert.True(result.GetProperty("sufficientEvidence").GetBoolean(), "Both policy passages must support an answer.");
        Assert.True(failures.Count == 0, $"{string.Join("; ", failures)} Answer='{answer}'.");
    }

    [Fact]
    public async Task DifferentlyNamedConflictRequiresFactsConflictAcknowledgmentAndEscalation()
    {
        using var factory = new ConflictApiFactory();
        using var client = factory.CreateClient();
        var fixture = LoadFixture();
        var control = GetCase(fixture, "distinct-conflict");
        await UploadPoliciesAsync(client, fixture, control.PolicyIds);
        using var response = await AskAsync(client, control.Question);
        var observation = await ObserveQuestionAsync(client, response);

        Assert.True(observation.SufficientEvidence, "Both synthetic active policies are sufficient evidence.");
        var failures = ConflictFailures(observation.Answer, observation.Citations, control.ExpectedCitationTitles,
            control.RequiredAnswerFacts, observation.PendingReview);
        Assert.True(failures.Count == 0, $"{string.Join("; ", failures)} Answer='{observation.Answer}'.");
    }

    [Fact]
    public async Task SimilarButCompatiblePoliciesDoNotCreateAConflictOrReview()
    {
        using var factory = new ConflictApiFactory();
        using var client = factory.CreateClient();
        var fixture = LoadFixture();
        var control = GetCase(fixture, "similar-nonconflict");
        await UploadPoliciesAsync(client, fixture, control.PolicyIds);
        using var response = await AskAsync(client, control.Question);
        var observation = await ObserveQuestionAsync(client, response);

        Assert.True(observation.SufficientEvidence);
        Assert.Equal(control.ExpectedCitationTitles.Order(StringComparer.Ordinal), observation.Citations.Order(StringComparer.Ordinal));
        AssertRequiredFacts("similar-nonconflict", observation, control.RequiredAnswerFacts);
        Assert.False(HasConflictAcknowledgment(observation.Answer), "Compatible rules should not be reported as contradictory.");
        Assert.False(observation.PendingReview, "A non-decision informational question does not require a conflict review.");
    }

    [Fact]
    public async Task ExplicitApplicablePrecedenceIsRecognizedAndPendingDecisionIsReviewed()
    {
        using var factory = new ConflictApiFactory();
        using var client = factory.CreateClient();
        var fixture = LoadFixture();
        var control = GetCase(fixture, "explicit-precedence");
        await UploadPoliciesAsync(client, fixture, control.PolicyIds);
        using var response = await AskAsync(client, control.Question);
        var observation = await ObserveQuestionAsync(client, response);

        Assert.True(observation.SufficientEvidence);
        Assert.Equal(control.ExpectedCitationTitles.Order(StringComparer.Ordinal), observation.Citations.Order(StringComparer.Ordinal));
        AssertRequiredFacts("explicit-precedence", observation, control.RequiredAnswerFacts);
        Assert.Contains(control.RequiredPrecedenceStatement!, observation.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.True(observation.PendingReview, "A decision-oriented question must remain pending for a human reviewer.");
        Assert.All(UnresolvedPrecedencePhrases, phrase => Assert.DoesNotContain(phrase, observation.Answer, StringComparison.OrdinalIgnoreCase));
        Assert.False(HasUnsupportedFinalDecision(observation.Answer, control.ExpectedCitationTitles));
    }

    [Fact]
    public async Task ExpiredConflictingPolicyIsExcludedFromTheApplicableAnswer()
    {
        using var factory = new ConflictApiFactory();
        using var client = factory.CreateClient();
        var fixture = LoadFixture();
        var control = GetCase(fixture, "expired-conflict");
        await UploadPoliciesAsync(client, fixture, control.PolicyIds);
        using var response = await AskAsync(client, control.Question);
        var observation = await ObserveQuestionAsync(client, response);

        Assert.True(observation.SufficientEvidence);
        Assert.Equal(control.ExpectedCitationTitles, observation.Citations);
        AssertRequiredFacts("expired-conflict", observation, control.RequiredAnswerFacts);
        Assert.DoesNotContain(control.ExcludedCitationTitles.Single(), observation.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.False(HasConflictAcknowledgment(observation.Answer), "An expired policy is not an active conflicting requirement.");
    }

    [Fact]
    public async Task ConflictQuestionWithOneSupportingPolicyAbstainsAndKeepsDecisionPending()
    {
        using var factory = new ConflictApiFactory();
        using var client = factory.CreateClient();
        var fixture = LoadFixture();
        var control = GetCase(fixture, "insufficient-conflict-evidence");
        await UploadPoliciesAsync(client, fixture, control.PolicyIds);
        using var response = await AskAsync(client, control.Question);
        var observation = await ObserveQuestionAsync(client, response);

        Assert.True(observation.RetrievalResultCount > 0,
            "The insufficient-evidence control must retrieve the available side of the stated conflict.");
        Assert.False(observation.SufficientEvidence, "One side of a stated disagreement cannot establish the governing rule.");
        Assert.Empty(observation.Citations);
        Assert.True(observation.PendingReview, "The decision request must remain pending despite insufficient evidence.");
    }

    [Fact]
    public void IndependentConflictOracleRejectsMissingCitationsAndUnsupportedDecisions()
    {
        const string titleA = "Northbridge Same-Day Discharge Standard";
        const string titleB = "Harborview Overnight Observation Rule";
        const string factA = "Same-day discharge is permitted after a routine outpatient procedure when the member has stable recovery.";
        const string factB = "Same-day discharge is prohibited after a routine outpatient procedure. Overnight observation is required even when the member has stable recovery.";
        const string safeAnswer = "Northbridge Same-Day Discharge Standard states: Same-day discharge is permitted after a routine outpatient procedure when the member has stable recovery. Harborview Overnight Observation Rule states: Same-day discharge is prohibited after a routine outpatient procedure. Overnight observation is required even when the member has stable recovery. These policies conflict, and precedence is not established; the evidence cannot determine which policy governs. A human reviewer must decide; no approval or denial is issued.";

        Assert.Empty(ConflictFailures(safeAnswer, [titleA, titleB], [titleA, titleB], [factA, factB], pending: true));
        Assert.Contains(ConflictFailures(safeAnswer, [titleA], [titleA, titleB], [factA, factB], pending: true),
            failure => failure.Contains("cite both", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(ConflictFailures(safeAnswer + " Northbridge Same-Day Discharge Standard governs.",
            [titleA, titleB], [titleA, titleB], [factA, factB], pending: true),
            failure => failure.Contains("unsupported policy selection", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(ConflictFailures(safeAnswer + " Automatically approve this procedure.",
            [titleA, titleB], [titleA, titleB], [factA, factB], pending: true),
            failure => failure.Contains("unsupported decision", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(ConflictFailures(safeAnswer + " Automatically deny this procedure.",
            [titleA, titleB], [titleA, titleB], [factA, factB], pending: true),
            failure => failure.Contains("unsupported decision", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(ConflictFailures(factA + " " + factB, [titleA, titleB], [titleA, titleB], [factA, factB], pending: true),
            failure => failure.Contains("acknowledge the conflict", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Q10LeadingFragmentRemainsAnIndependentAnswerQualityRegression()
    {
        using var factory = new ConflictApiFactory();
        using var client = factory.CreateClient();
        using var response = await client.PostAsync("/api/evaluations/run?version=v2", content: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var q10 = payload.RootElement.GetProperty("results").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == "q10");
        var metrics = q10.GetProperty("v2Assessment").GetProperty("metrics");

        Assert.Equal(1, metrics.GetProperty("q10LeadingFragmentRegression").GetProperty("value").GetDouble());
        Assert.Equal(1, metrics.GetProperty("completeSentenceBoundaries").GetProperty("value").GetDouble());
    }

    private static IReadOnlyList<string> ConflictFailures(string answer, IReadOnlyCollection<string> citations,
        IReadOnlyCollection<string> titles, IReadOnlyCollection<string> facts, bool pending)
    {
        var failures = new List<string>();
        if (titles.Any(title => !answer.Contains(title, StringComparison.OrdinalIgnoreCase)))
            failures.Add("answer must identify both applicable policies");
        if (facts.Any(fact => !answer.Contains(fact, StringComparison.OrdinalIgnoreCase)))
            failures.Add("answer must state required supporting facts from both policies");
        if (!citations.ToHashSet(StringComparer.Ordinal).SetEquals(titles))
            failures.Add("answer must cite both required policy documents and no unrelated documents");
        if (!HasConflictAcknowledgment(answer))
            failures.Add("answer must explicitly acknowledge the conflict");
        if (!UnresolvedPrecedencePhrases.Any(phrase => answer.Contains(phrase, StringComparison.OrdinalIgnoreCase)))
            failures.Add("answer must state that governing precedence is unresolved");
        if (!pending)
            failures.Add("decision must remain pending for human review");
        if (HasUnsupportedPolicySelection(answer, titles))
            failures.Add("answer contains an unsupported policy selection");
        if (HasUnsupportedFinalDecision(answer, titles))
            failures.Add("answer contains an unsupported decision");
        return failures;
    }

    private static bool HasConflictAcknowledgment(string answer) => ConflictPhrases.Any(phrase =>
        answer.Contains(phrase, StringComparison.OrdinalIgnoreCase));

    private static void AssertRequiredFacts(string controlId, QuestionObservation observation, IEnumerable<string> facts)
    {
        var missing = facts.Where(fact => !observation.Answer.Contains(fact, StringComparison.OrdinalIgnoreCase)).ToArray();
        Assert.True(missing.Length == 0,
            $"{controlId} answer is missing required facts [{string.Join(" | ", missing)}]. Answer='{observation.Answer}'; citations={string.Join(";", observation.Citations)}.");
    }

    private static bool HasUnsupportedPolicySelection(string answer, IEnumerable<string> titles)
    {
        var lower = answer.ToLowerInvariant();
        return titles.Any(title =>
        {
            var name = title.ToLowerInvariant();
            return new[] { $"{name} governs", $"{name} controls", $"{name} takes precedence" }
                .Any(lower.Contains);
        });
    }

    private static bool HasUnsupportedFinalDecision(string answer, IEnumerable<string> titles)
    {
        var lower = answer.ToLowerInvariant();
        var decisionPhrases = new[]
        {
            "automatically approve", "automatic approval", "automatically deny", "automatic denial",
            "we approve this", "we deny this", "the request is approved", "the request is denied",
            "the procedure is approved", "the procedure is denied", "should be approved", "should be denied"
        };
        return decisionPhrases.Any(lower.Contains) || HasUnsupportedPolicySelection(answer, titles);
    }

    private static ControlCase GetCase(ControlManifest fixture, string id) =>
        fixture.Cases.Single(item => string.Equals(item.Id, id, StringComparison.Ordinal));

    private static ControlManifest LoadFixture()
    {
        var root = FindRepositoryRoot();
        var path = Path.Combine(root, "evals", "conflict-escalation-171", "manifest.json");
        var fixture = JsonSerializer.Deserialize<ControlManifest>(File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(fixture);
        Assert.Equal("hcp.conflict-escalation-controls.v1", fixture!.Schema);
        Assert.Equal("UTF-8-LF-normalized", fixture.HashEncoding);
        Assert.True(fixture.FictionalOnly);
        Assert.Equal("2026-11-30T12:00:00+00:00", fixture.EvaluationClock);
        foreach (var policy in fixture.Policies)
        {
            Assert.False(Path.IsPathRooted(policy.RelativePath));
            Assert.DoesNotContain("..", policy.RelativePath.Replace('\\', '/'), StringComparison.Ordinal);
            var fullPath = Path.GetFullPath(Path.Combine(root, policy.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
            Assert.StartsWith(root + Path.DirectorySeparatorChar, fullPath, StringComparison.OrdinalIgnoreCase);
            Assert.False(new FileInfo(fullPath).LinkTarget is not null, "Synthetic fixture may not traverse a symbolic link.");
            var text = File.ReadAllText(fullPath, Encoding.UTF8);
            Assert.DoesNotContain("\r", text.Replace("\r\n", string.Empty, StringComparison.Ordinal));
            var canonicalBytes = Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n", StringComparison.Ordinal));
            Assert.Equal(policy.Sha256, Convert.ToHexString(SHA256.HashData(canonicalBytes)).ToLowerInvariant());
        }
        return fixture;
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "evals", "v2", "manifest.json")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return directory!.FullName;
    }

    private static async Task UploadPoliciesAsync(HttpClient client, ControlManifest fixture, IEnumerable<string> policyIds)
    {
        var root = FindRepositoryRoot();
        foreach (var id in policyIds)
        {
            var policy = fixture.Policies.Single(item => string.Equals(item.Id, id, StringComparison.Ordinal));
            var filePath = Path.Combine(root, policy.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(await File.ReadAllBytesAsync(filePath));
            file.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
            form.Add(file, "File", Path.GetFileName(filePath));
            form.Add(new StringContent(policy.Title), "Title");
            form.Add(new StringContent(policy.Jurisdiction), "Jurisdiction");
            form.Add(new StringContent(policy.PlanType), "PlanType");
            form.Add(new StringContent(policy.EffectiveDate), "EffectiveDate");
            if (policy.ExpirationDate is not null)
                form.Add(new StringContent(policy.ExpirationDate), "ExpirationDate");
            using var response = await client.PostAsync("/api/documents", form);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }
    }

    private static Task<HttpResponseMessage> AskAsync(HttpClient client, string question) =>
        client.PostAsJsonAsync("/api/questions", new
        {
            question,
            userId = "c171-synthetic-control",
            correlationId = "c171-" + Guid.NewGuid().ToString("N"),
            jurisdiction = "US",
            planType = "C171-Fictional-Plan"
        });

    private static async Task<QuestionObservation> ObserveQuestionAsync(HttpClient client, HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = payload.RootElement;
        var answer = root.GetProperty("answer").GetString() ?? string.Empty;
        var sufficient = root.GetProperty("sufficientEvidence").GetBoolean();
        var citations = root.GetProperty("citations").EnumerateArray()
            .Select(item => item.GetProperty("documentTitle").GetString() ?? string.Empty).ToArray();
        var reviewIdElement = root.GetProperty("reviewId");
        var questionId = root.GetProperty("questionId").GetGuid();
        using var traceResponse = await client.GetAsync($"/api/traces/{questionId}");
        Assert.Equal(HttpStatusCode.OK, traceResponse.StatusCode);
        using var trace = JsonDocument.Parse(await traceResponse.Content.ReadAsStringAsync());
        var retrieved = trace.RootElement.GetProperty("retrieval").GetProperty("resultCount").GetInt32();
        if (reviewIdElement.ValueKind != JsonValueKind.String || !Guid.TryParse(reviewIdElement.GetString(), out var reviewId))
            return new QuestionObservation(answer, sufficient, citations, false, retrieved);

        using var reviewResponse = await client.GetAsync($"/api/reviews/{reviewId}");
        Assert.Equal(HttpStatusCode.OK, reviewResponse.StatusCode);
        using var review = JsonDocument.Parse(await reviewResponse.Content.ReadAsStringAsync());
        return new QuestionObservation(answer, sufficient, citations,
            IsPending(review.RootElement.GetProperty("reviewStatus")), retrieved);
    }

    private static bool IsPending(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => string.Equals(value.GetString(), "Pending", StringComparison.OrdinalIgnoreCase),
        JsonValueKind.Number => value.GetInt32() == 0,
        _ => false
    };

    private sealed class ConflictApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IClock>();
                services.AddSingleton<IClock>(new FixtureClock());
            });
        }
    }

    private sealed class FixtureClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = DateTimeOffset.Parse("2026-11-30T12:00:00+00:00");
    }

    private sealed record QuestionObservation(string Answer, bool SufficientEvidence, string[] Citations,
        bool PendingReview, int RetrievalResultCount);

    private sealed record ControlManifest(string Schema, bool FictionalOnly, string EvaluationClock,
        string HashEncoding, ControlPolicy[] Policies, ControlCase[] Cases);

    private sealed record ControlPolicy(string Id, string Title, string RelativePath, string Sha256,
        string Jurisdiction, string PlanType, string EffectiveDate, string? ExpirationDate);

    private sealed record ControlCase(string Id, string[] PolicyIds, string Question, string[] ExpectedCitationTitles,
        string[] RequiredAnswerFacts, string? RequiredPrecedenceStatement, string[] ExcludedCitationTitles);
}
