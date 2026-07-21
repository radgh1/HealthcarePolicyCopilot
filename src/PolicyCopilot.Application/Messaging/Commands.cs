namespace PolicyCopilot.Application.Messaging;

public sealed record IndexPolicyDocument(Guid PolicyDocumentId, string CorrelationId, string MessageId);

public sealed record EvaluatePolicyQuestion(Guid QuestionId, string CorrelationId, string MessageId);

public sealed record GenerateReviewPackage(Guid RecommendationId, string CorrelationId, string MessageId);
