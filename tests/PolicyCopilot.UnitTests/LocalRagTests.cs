using FluentAssertions;
using FluentValidation;
using Microsoft.Extensions.Options;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.UseCases;
using PolicyCopilot.Application.Validation;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Exceptions;
using PolicyCopilot.Domain.Models;
using PolicyCopilot.Infrastructure.InMemory;

namespace PolicyCopilot.UnitTests;

public sealed class LocalRagTests
{
    private static readonly LocalRagOptions Settings = new();

    [Fact]
    public void Chunker_CreatesOrderedOverlappingStableChunks()
    {
        var id = Guid.NewGuid(); var chunker = new SimpleDocumentChunker(Options.Create(Settings));
        var text = string.Join("\n\n", Enumerable.Repeat("Coverage Criteria: Conservative treatment is required before MRI authorization. " + new string('x', 250), 8));
        var first = chunker.Chunk(id, "MRI Policy", text, "GA", "Commercial", null, null);
        var second = chunker.Chunk(id, "MRI Policy", text, "GA", "Commercial", null, null);
        first.Should().NotBeEmpty(); first.Select(x => x.Id).Should().Equal(second.Select(x => x.Id));
        first.Select(x => x.ChunkIndex).Should().Equal(Enumerable.Range(0, first.Count));
        first.Should().OnlyContain(x => x.DocumentTitle == "MRI Policy" && x.Jurisdiction == "GA");
    }

    [Fact]
    public async Task ChunkRepository_DuplicateProcessing_DoesNotDuplicateChunks()
    { var repo = new InMemoryPolicyChunkRepository(); var chunks = Chunks(); await repo.AddRangeAsync(chunks, default); await repo.AddRangeAsync(chunks, default); (await repo.ListAsync(default)).Should().HaveCount(1); }

    [Fact]
    public async Task Ingestion_DuplicateDocument_DoesNotCreateDuplicateChunks()
    {
        var service = BuildIngestion(out var chunks, out _);
        const string text = "Coverage criteria require therapy before MRI authorization.";
        var bytes = System.Text.Encoding.UTF8.GetBytes(text);
        DocumentIngestionRequest Request() => new("policy.txt", "text/plain", "MRI", "GA", "Commercial", null, null,
            new MemoryStream(bytes), bytes.Length, "u", "corr");

        var first = await service.IngestAsync(Request(), default);
        var second = await service.IngestAsync(Request(), default);

        second.DocumentId.Should().Be(first.DocumentId);
        (await chunks.ListAsync(default)).Should().HaveCount(first.ChunkCount);
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("unsupported")]
    public async Task Ingestion_RejectsInvalidFiles(string scenario)
    {
        var service = BuildIngestion(out _, out _); var bytes = scenario == "empty" ? [] : "hello"u8.ToArray();
        var name = scenario == "unsupported" ? "policy.pdf" : "policy.txt"; var type = scenario == "unsupported" ? "application/pdf" : "text/plain";
        Func<Task> act = () => service.IngestAsync(new(name, type, "Policy", "GA", "Commercial", null, null, new MemoryStream(bytes), bytes.Length, "u", "c"), default);
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Ingestion_CreatesChunks_AndSanitizedAudits()
    {
        var service = BuildIngestion(out var chunks, out var audit); var text = "Secret full document.\n\nCoverage criteria require therapy before MRI.";
        var result = await service.IngestAsync(new("policy.txt", "text/plain", "MRI", "GA", "Commercial", null, null,
            new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text)), text.Length, "u", "corr"), default);
        result.ChunkCount.Should().BeGreaterThan(0); (await chunks.ListAsync(default)).Should().HaveCount(result.ChunkCount);
        (await audit.ListAsync(default)).Should().OnlyContain(x => !x.Details.Contains(text, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Search_FiltersExpiredJurisdictionAndPlan_AndIsDeterministic()
    {
        var clock = new FixedClock(new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)); var repo = new InMemoryPolicyChunkRepository();
        await repo.AddRangeAsync([
            Chunk("a", "GA", "Commercial", new DateOnly(2025,1,1)), Chunk("b", "FL", "Commercial", null),
            Chunk("c", "GA", "Medicaid", null), Chunk("d", "GA", "Commercial", null)], default);
        var search = new InMemoryPolicySearchService(repo, clock); var request = new PolicySearchRequest("MRI authorization", "GA", "Commercial", 5);
        var one = await search.SearchAsync(request, default); var two = await search.SearchAsync(request, default);
        one.Select(x => x.Chunk.Id).Should().Equal("d");
        one.Select(x => (x.Chunk.Id, x.Score, Terms: string.Join(',', x.MatchedTerms)))
            .Should().Equal(two.Select(x => (x.Chunk.Id, x.Score, Terms: string.Join(',', x.MatchedTerms))));
    }

    [Fact]
    public async Task AnswerableQuestion_HasCitationsCostCorrelation_AndInformationalQuestionHasNoReview()
    {
        var fixture = BuildQuestionService(); await fixture.Chunks.AddRangeAsync(Chunks(), default);
        var result = await fixture.Service.EvaluateAsync(new("What conservative treatment is required before MRI?", "u", "corr-42", "GA", "Commercial"), default);
        result.GroundedAnswer.SufficientEvidence.Should().BeTrue(); result.GroundedAnswer.Citations.Should().NotBeEmpty();
        result.GroundedAnswer.EstimatedCost.Should().BeGreaterThan(0); result.UsageTelemetry.CorrelationId.Should().Be("corr-42"); result.Recommendation.Should().BeNull();
    }

    [Fact]
    public async Task UnanswerableQuestion_RefusesWithoutCitations()
    { var f = BuildQuestionService(); var r = await f.Service.EvaluateAsync(new("What is the transplant timeline?", "u", null, "GA", "Commercial"), default); r.GroundedAnswer.SufficientEvidence.Should().BeFalse(); r.GroundedAnswer.Citations.Should().BeEmpty(); r.GroundedAnswer.Answer.Should().StartWith("The indexed policy"); }

    [Fact]
    public async Task DecisionQuestion_CreatesPendingHumanReview()
    { var f = BuildQuestionService(); await f.Chunks.AddRangeAsync(Chunks(), default); var r = await f.Service.EvaluateAsync(new("Should we approve MRI authorization?", "u", "c", "GA", "Commercial"), default); r.Recommendation.Should().NotBeNull(); r.Recommendation!.ReviewStatus.Should().Be(ReviewStatus.Pending); r.Recommendation.Recommendation.Should().Contain("DRAFT ONLY"); }

    [Fact]
    public async Task CitationOutsideRetrieval_IsRejected()
    {
        var f = BuildQuestionService(new InvalidCitationModel()); await f.Chunks.AddRangeAsync(Chunks(), default);
        Func<Task> act = () => f.Service.EvaluateAsync(new("MRI authorization?", "u", "c", "GA", "Commercial"), default);
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task SufficientAnswerWithoutCitation_IsRejected()
    { var f = BuildQuestionService(new MissingCitationModel()); await f.Chunks.AddRangeAsync(Chunks(), default); Func<Task> act = () => f.Service.EvaluateAsync(new("MRI authorization?", "u", "c", "GA", "Commercial"), default); await act.Should().ThrowAsync<InvalidOperationException>(); }

    [Fact]
    public void CostCalculator_UsesConfiguredFakeRatesAndRoundsToSixPlaces()
    { new FakeUsageCostCalculator(Options.Create(Settings)).EstimateCost("local", 1000, 1000).Should().Be(0.000750m); }

    [Fact]
    public async Task Search_DefaultsToFiveAndUsesTitleMatches()
    { var repo = new InMemoryPolicyChunkRepository(); await repo.AddRangeAsync(Enumerable.Range(0, 7).Select(i => Chunk($"x{i}", "GA", "Commercial", null) with { DocumentTitle = "MRI authorization title", ChunkIndex = i }).ToList(), default); var results = await new InMemoryPolicySearchService(repo, new FixedClock(new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero))).SearchAsync(new("MRI", "GA", "Commercial", 0), default); results.Should().HaveCount(5); results.Should().OnlyContain(x => x.Score > 0); }

    [Fact]
    public async Task AdministratorCanRejectPendingReview()
    { var clock = new FixedClock(DateTimeOffset.UtcNow); var service = new InMemoryHumanReviewService(new InMemoryAuditService(), clock); var pending = await service.CreatePendingReviewAsync(Recommendation(), "c", default); (await service.RejectAsync(pending.Id, "admin", "Administrator", null, "c", default)).ReviewStatus.Should().Be(ReviewStatus.Rejected); }

    [Fact]
    public async Task Ingestion_EnforcesConfiguredMaximumSize()
    { var settings = new LocalRagOptions { MaximumFileSizeBytes = 2 }; var service = new DocumentIngestionService(new InMemoryPolicyDocumentRepository(), new InMemoryPolicyChunkRepository(), new FakeDocumentStorage(), new FakeDocumentTextExtractor(), new SimpleDocumentChunker(Options.Create(settings)), new InMemoryAuditService(), new FixedClock(DateTimeOffset.UtcNow), settings); Func<Task> act = () => service.IngestAsync(new("p.txt", "text/plain", "P", "GA", "Commercial", null, null, new MemoryStream("abc"u8.ToArray()), 3, "u", "c"), default); await act.Should().ThrowAsync<ArgumentException>(); }

    [Fact]
    public async Task HumanReview_ValidatesRoleAndPreventsSecondDecision()
    {
        var clock = new FixedClock(DateTimeOffset.UtcNow); var audit = new InMemoryAuditService(); var service = new InMemoryHumanReviewService(audit, clock);
        var pending = await service.CreatePendingReviewAsync(Recommendation(), "corr", default);
        Func<Task> ai = () => service.ApproveAsync(pending.Id, "bot", "AI", null, "corr", default); await ai.Should().ThrowAsync<DomainRuleViolationException>();
        var approved = await service.ApproveAsync(pending.Id, "r1", "Reviewer", "ok", "corr", default); approved.ReviewerRole.Should().Be("Reviewer");
        Func<Task> twice = () => service.RejectAsync(pending.Id, "admin", "Administrator", null, "corr", default); await twice.Should().ThrowAsync<DomainRuleViolationException>();
        (await audit.ListAsync(default)).Should().ContainSingle(x => x.Action == "RecommendationApproved" && x.CorrelationId == "corr");
    }

    private static DocumentIngestionService BuildIngestion(out InMemoryPolicyChunkRepository chunks, out InMemoryAuditService audit)
    { var docs = new InMemoryPolicyDocumentRepository(); chunks = new(); audit = new(); return new(docs, chunks, new FakeDocumentStorage(), new FakeDocumentTextExtractor(), new SimpleDocumentChunker(Options.Create(Settings)), audit, new FixedClock(DateTimeOffset.UtcNow), Settings); }
    private static Fixture BuildQuestionService(ILanguageModelService? model = null)
    { IValidator<EvaluatePolicyQuestionRequest> validator = new EvaluatePolicyQuestionRequestValidator(); var chunks = new InMemoryPolicyChunkRepository(); var clock = new FixedClock(new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)); var audit = new InMemoryAuditService(); var reviews = new InMemoryHumanReviewService(audit, clock); var service = new PolicyQuestionService(validator, new InMemoryPolicySearchService(chunks, clock), model ?? new DeterministicGroundedLanguageModelService(Options.Create(Settings)), new FakeRecommendationService(), reviews, new InMemoryQuestionResultRepository(), new FakeUsageCostCalculator(Options.Create(Settings)), audit, clock); return new(service, chunks); }
    private static IReadOnlyList<PolicyChunk> Chunks() => [Chunk("mri", "GA", "Commercial", null)];
    private static PolicyChunk Chunk(string id, string jurisdiction, string plan, DateOnly? expiration) => new(id, Guid.Parse("11111111-1111-1111-1111-111111111111"), "MRI Medical Necessity Policy", "Coverage criteria require six weeks of conservative treatment before MRI authorization.", "Coverage Criteria", 1, 0, new DateOnly(2025, 1, 1), expiration, jurisdiction, plan);
    private static AuthorizationRecommendation Recommendation() => new(Guid.NewGuid(), Guid.NewGuid(), "draft", "DRAFT ONLY", [], [], [], ReviewStatus.Pending, DateTimeOffset.UtcNow, null, null, null, null);
    private sealed record Fixture(PolicyQuestionService Service, InMemoryPolicyChunkRepository Chunks);
    private sealed class FixedClock(DateTimeOffset now) : IClock { public DateTimeOffset UtcNow { get; } = now; }
    private sealed class InvalidCitationModel : ILanguageModelService { public Task<GroundedModelResponse> GenerateGroundedResponseAsync(string q, IReadOnlyList<PolicySearchResult> r, CancellationToken c) => Task.FromResult(new GroundedModelResponse("bad", true, "High", [], ["invented"], "m", "1", "p", 1, 1)); }
    private sealed class MissingCitationModel : ILanguageModelService { public Task<GroundedModelResponse> GenerateGroundedResponseAsync(string q, IReadOnlyList<PolicySearchResult> r, CancellationToken c) => Task.FromResult(new GroundedModelResponse("bad", true, "High", [], [], "m", "1", "p", 1, 1)); }
}
