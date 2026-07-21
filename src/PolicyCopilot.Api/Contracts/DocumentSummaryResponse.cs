namespace PolicyCopilot.Api.Contracts;

public sealed record DocumentSummaryResponse(
    Guid Id,
    string FileName,
    string Title,
    string Jurisdiction,
    string PlanType,
    DateTimeOffset UploadedAt);
