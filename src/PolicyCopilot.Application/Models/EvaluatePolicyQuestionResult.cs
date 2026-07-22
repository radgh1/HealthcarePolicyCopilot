using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.Models;

public sealed record EvaluatePolicyQuestionResult(
    PolicyQuestion Question,
    GroundedAnswer GroundedAnswer,
    AuthorizationRecommendation? Recommendation,
    UsageTelemetry UsageTelemetry);
