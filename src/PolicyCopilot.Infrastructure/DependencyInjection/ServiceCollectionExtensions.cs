using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.UseCases;
using PolicyCopilot.Application.Validation;
using PolicyCopilot.Infrastructure.InMemory;

namespace PolicyCopilot.Infrastructure.DependencyInjection;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPolicyCopilotLocalMvp(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<LocalRagOptions>(configuration.GetSection(LocalRagOptions.SectionName));
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<LocalRagOptions>>().Value);
        services.AddSingleton<IPolicyDocumentRepository, InMemoryPolicyDocumentRepository>();
        services.AddSingleton<IPolicyChunkRepository, InMemoryPolicyChunkRepository>();
        services.AddSingleton<IQuestionResultRepository, InMemoryQuestionResultRepository>();

        services.AddSingleton<IDocumentStorage, FakeDocumentStorage>();
        services.AddSingleton<IDocumentTextExtractor, FakeDocumentTextExtractor>();
        services.AddSingleton<IDocumentChunker, SimpleDocumentChunker>();
        services.AddSingleton<IEmbeddingService, FakeEmbeddingService>();
        services.AddSingleton<IPolicySearchService, InMemoryPolicySearchService>();
        services.AddSingleton<ILanguageModelService, DeterministicGroundedLanguageModelService>();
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
        services.AddScoped<DocumentIngestionService>();

        return services;
    }
}
