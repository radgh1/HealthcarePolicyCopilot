namespace PolicyCopilot.Application.Models;

public sealed class LocalRagOptions
{
    public const string SectionName = "LocalRag";

    public long MaximumFileSizeBytes { get; set; } = 2 * 1024 * 1024;
    public int TargetChunkCharacters { get; set; } = 700;
    public int ChunkOverlapCharacters { get; set; } = 100;
    public double MinimumRelevanceScore { get; set; } = 2.0;
    public decimal InputCostPerThousandTokens { get; set; } = 0.00015m;
    public decimal OutputCostPerThousandTokens { get; set; } = 0.00060m;
}
