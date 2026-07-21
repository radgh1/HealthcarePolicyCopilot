using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.UseCases;
using PolicyCopilot.Application.Validation;
using PolicyCopilot.Infrastructure.InMemory;

namespace PolicyCopilot.Infrastructure.DependencyInjection;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPolicyCopilotLocalMvp(this IServiceCollection services)
    {
        services.AddSingleton<IPolicyDocumentRepository, InMemoryPolicyDocumentRepository>();
        services.AddSingleton<IPolicyChunkRepository, InMemoryPolicyChunkRepository>();
        services.AddSingleton<IQuestionResultRepository, InMemoryQuestionResultRepository>();

        services.AddSingleton<IDocumentStorage, FakeDocumentStorage>();
        services.AddSingleton<IDocumentTextExtractor, FakeDocumentTextExtractor>();
        services.AddSingleton<IDocumentChunker, FakeDocumentChunker>();
        services.AddSingleton<IEmbeddingService, FakeEmbeddingService>();
        services.AddSingleton<IPolicySearchService, FakePolicySearchService>();
        services.AddSingleton<ILanguageModelService, FakeLanguageModelService>();
        services.AddSingleton<IRecommendationService, FakeRecommendationService>();
        services.AddSingleton<IMessagePublisher, InMemoryMessagePublisher>();
        services.AddSingleton<IEventPublisher, InMemoryEventPublisher>();
        services.AddSingleton<IUsageCostCalculator, FakeUsageCostCalculator>();
        services.AddSingleton<ITelemetryRedactor, DefaultTelemetryRedactor>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IAuditService, InMemoryAuditService>();
        services.AddSingleton<IHumanReviewService, InMemoryHumanReviewService>();

        services.AddScoped<IValidator<EvaluatePolicyQuestionRequest>, EvaluatePolicyQuestionRequestValidator>();
        services.AddScoped<PolicyQuestionService>();

        return services;
    }
}
