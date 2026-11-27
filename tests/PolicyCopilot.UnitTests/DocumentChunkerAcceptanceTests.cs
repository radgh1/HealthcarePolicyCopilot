using Microsoft.Extensions.Options;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Domain.Models;
using PolicyCopilot.Infrastructure.InMemory;

namespace PolicyCopilot.UnitTests;

public sealed class DocumentChunkerAcceptanceTests
{
    private static readonly Guid DocumentId = Guid.Parse("8c2f8a7d-8f94-42e8-9f39-0613f2a4e127");

    [Fact]
    public void LongTextPreservesEveryNonWhitespaceCharacterInSourceOrder()
    {
        const string source = "Alpha beta;charlie delta. Echo foxtrot;golf.";

        var chunks = Chunk(source, target: 16, overlap: 0);

        Assert.Equal(WithoutWhitespace(source), WithoutWhitespace(string.Concat(chunks.Select(x => x.Content))));
    }

    [Fact]
    public void PeriodAtASelectedSplitBoundaryRemainsInThePriorChunk()
    {
        var chunks = Chunk("Alpha beta.charlie delta", target: 16, overlap: 0);

        Assert.Collection(chunks,
            first => Assert.Equal("Alpha beta.", first.Content),
            second => Assert.Equal("charlie delta", second.Content));
    }

    [Fact]
    public void SemicolonAtASelectedSplitBoundaryRemainsInThePriorChunk()
    {
        var chunks = Chunk("Alpha beta;charlie delta", target: 16, overlap: 0);

        Assert.Collection(chunks,
            first => Assert.Equal("Alpha beta;", first.Content),
            second => Assert.Equal("charlie delta", second.Content));
    }

    [Fact]
    public void WhitespaceBoundaryDoesNotSplitOrReorderWords()
    {
        const string source = "Alpha beta charlie delta";

        var chunks = Chunk(source, target: 16, overlap: 0);

        Assert.Collection(chunks,
            first => Assert.Equal("Alpha beta", first.Content),
            second => Assert.Equal("charlie delta", second.Content));
        Assert.Equal(WithoutWhitespace(source), WithoutWhitespace(string.Concat(chunks.Select(x => x.Content))));
    }

    [Fact]
    public void HardMaximumIncludesConfiguredOverlapAndInterChunkSeparator()
    {
        const int target = 20;
        const int overlap = 5;
        const string source = "ABCDEFGHIJKLMNOPQRST\n\nabcdefghijklmnopqrst";

        var chunks = Chunk(source, target, overlap);

        Assert.True(chunks.Count >= 3);
        Assert.All(chunks, chunk => Assert.InRange(chunk.Content.Length, 1, target));
        Assert.Equal(target, chunks[0].Content.Length);
        Assert.Equal(overlap, LongestSuffixPrefix(chunks[0].Content, chunks[1].Content));

        var reconstructed = chunks[0].Content;
        for (var index = 1; index < chunks.Count; index++)
        {
            var shared = LongestSuffixPrefix(chunks[index - 1].Content, chunks[index].Content);
            Assert.InRange(shared, 0, overlap);
            reconstructed += chunks[index].Content[shared..];
        }
        Assert.Equal(source, reconstructed);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void AdjacentChunkOverlapRespectsTheConfiguredBound(int overlap)
    {
        const int target = 28;
        var source = string.Join(' ', Enumerable.Range(0, 16).Select(index => $"token{index:D2}"));

        var chunks = Chunk(source, target, overlap);
        var sharedLengths = chunks.Zip(chunks.Skip(1), (left, right) => LongestSuffixPrefix(left.Content, right.Content));

        Assert.True(chunks.Count > 1);
        Assert.All(sharedLengths, shared => Assert.InRange(shared, 0, overlap));
        if (overlap == 0)
        {
            Assert.All(sharedLengths, shared => Assert.Equal(0, shared));
        }
        else
        {
            Assert.Contains(sharedLengths, shared => shared > 0);
        }
    }

    [Fact]
    public void OutputAndIdentifiersAreDeterministicForTheSameInput()
    {
        const string source = "Coverage Criteria: stable text.\n\nExclusions: another stable paragraph.";

        var first = Chunk(source, target: 24, overlap: 4);
        var second = Chunk(source, target: 24, overlap: 4);

        Assert.Equal(first, second);
        Assert.Equal(Enumerable.Range(0, first.Count), first.Select(chunk => chunk.ChunkIndex));
        Assert.Equal(Enumerable.Range(0, first.Count).Select(index => $"{DocumentId:N}-{index:D4}"), first.Select(chunk => chunk.Id));
    }

    [Fact]
    public void EmptyAndWhitespaceOnlyInputsProduceNoChunks()
    {
        Assert.Empty(Chunk(string.Empty, target: 16, overlap: 2));
        Assert.Empty(Chunk(" \t\r\n \r\n", target: 16, overlap: 2));
    }

    [Fact]
    public void CrLfAndParagraphBoundariesUseTheEstablishedNormalization()
    {
        const string source = "Coverage Criteria:\r\n  A line with multiple   spaces.\r\n\r\n\r\nExclusions:\r\n No text retained?";

        var chunks = Chunk(source, target: 256, overlap: 0);

        Assert.Collection(chunks, chunk => Assert.Equal(
            "Coverage Criteria:\n A line with multiple spaces.\n\nExclusions:\n No text retained?",
            chunk.Content));
    }

    [Fact]
    public void LongUnbrokenTextKeepsEveryCharacterAcrossHardSplits()
    {
        const string source = "abcdefghijklmnopqrstuvwxyz0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";

        var chunks = Chunk(source, target: 12, overlap: 0);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, chunk => Assert.InRange(chunk.Content.Length, 1, 12));
        Assert.Equal(source, string.Concat(chunks.Select(chunk => chunk.Content)));
    }

    [Fact]
    public void IndicesIdsAndDocumentMetadataRemainStableAcrossChunks()
    {
        var effectiveDate = new DateOnly(2025, 2, 3);
        var expirationDate = new DateOnly(2027, 11, 30);
        var chunker = CreateChunker(target: 32, overlap: 0);

        var chunks = chunker.Chunk(
            DocumentId,
            "Synthetic Policy",
            "Coverage Criteria:\n\nExclusions:\n\nDates:",
            "GA",
            "Commercial",
            effectiveDate,
            expirationDate);

        Assert.Equal(2, chunks.Count);
        Assert.Equal(new[] { 0, 1 }, chunks.Select(chunk => chunk.ChunkIndex));
        Assert.Equal(new[] { $"{DocumentId:N}-0000", $"{DocumentId:N}-0001" }, chunks.Select(chunk => chunk.Id));
        Assert.Equal(new[] { "Coverage Criteria", "Dates" }, chunks.Select(chunk => chunk.Section));
        Assert.All(chunks, chunk =>
        {
            Assert.Equal(DocumentId, chunk.PolicyDocumentId);
            Assert.Equal("Synthetic Policy", chunk.DocumentTitle);
            Assert.Equal(1, chunk.PageNumber);
            Assert.Equal(effectiveDate, chunk.EffectiveDate);
            Assert.Equal(expirationDate, chunk.ExpirationDate);
            Assert.Equal("GA", chunk.Jurisdiction);
            Assert.Equal("Commercial", chunk.PlanType);
        });
    }

    private static IReadOnlyList<PolicyChunk> Chunk(string text, int target, int overlap) =>
        CreateChunker(target, overlap).Chunk(
            DocumentId,
            "Acceptance Policy",
            text,
            "ZZ",
            "Synthetic",
            null,
            null);

    private static SimpleDocumentChunker CreateChunker(int target, int overlap) =>
        new(Options.Create(new LocalRagOptions
        {
            TargetChunkCharacters = target,
            ChunkOverlapCharacters = overlap
        }));

    private static string WithoutWhitespace(string value) =>
        string.Concat(value.Where(character => !char.IsWhiteSpace(character)));

    private static int LongestSuffixPrefix(string left, string right)
    {
        var maximum = Math.Min(left.Length, right.Length);
        for (var length = maximum; length > 0; length--)
        {
            if (left.AsSpan(left.Length - length, length).SequenceEqual(right.AsSpan(0, length)))
            {
                return length;
            }
        }

        return 0;
    }
}
