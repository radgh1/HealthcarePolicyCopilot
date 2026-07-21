namespace PolicyCopilot.Application.Messaging;

public sealed record PolicyDocumentUploaded(Guid PolicyDocumentId, string CorrelationId, string EventId);

public sealed record PolicyDocumentIndexed(Guid PolicyDocumentId, string CorrelationId, string EventId);

public sealed record RecommendationCreated(Guid RecommendationId, string CorrelationId, string EventId);

public sealed record RecommendationApproved(Guid RecommendationId, string CorrelationId, string EventId);

public sealed record RecommendationRejected(Guid RecommendationId, string CorrelationId, string EventId);
