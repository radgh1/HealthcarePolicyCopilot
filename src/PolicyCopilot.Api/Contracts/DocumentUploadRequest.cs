namespace PolicyCopilot.Api.Contracts;

public sealed class DocumentUploadRequest
{
    public required IFormFile File { get; init; }

    public required string Title { get; init; }

    public string Jurisdiction { get; init; } = "US";

    public string PlanType { get; init; } = "Commercial";

    public DateOnly? EffectiveDate { get; init; }

    public DateOnly? ExpirationDate { get; init; }

    /// <summary>Explicitly classifies a local fixture as synthetic for the gated development path.</summary>
    public bool SyntheticForDevelopment { get; init; }
}
