using PolicyCopilot.Domain.Enums;

namespace PolicyCopilot.Domain.Models;

public sealed record AuthorizationRecommendation(
    Guid Id,
    Guid QuestionId,
    string Summary,
    string Recommendation,
    IReadOnlyList<Citation> SupportingCitations,
    IReadOnlyList<string> MissingInformation,
    IReadOnlyList<string> RiskFlags,
    ReviewStatus ReviewStatus,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReviewedAt,
    string? ReviewerId,
    string? ReviewerRole,
    string? ReviewerComments);
