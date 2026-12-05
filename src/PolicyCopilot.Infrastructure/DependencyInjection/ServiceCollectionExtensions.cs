using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.UseCases;
using PolicyCopilot.Application.Validation;
using PolicyCopilot.Infrastructure.Configuration;
using PolicyCopilot.Infrastructure.InMemory;
using PolicyCopilot.Infrastructure.SemanticKernel;

namespace PolicyCopilot.Infrastructure.DependencyInjection;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPolicyCopilotLocalMvp(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<LocalRagOptions>(configuration.GetSection(LocalRagOptions.SectionName));
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<LocalRagOptions>>().Value);
        services.AddSingleton<IValidateOptions<LanguageModelProviderOptions>, LanguageModelProviderOptionsValidator>();
        services.AddOptions<LanguageModelProviderOptions>()
            .Bind(configuration.GetSection(LanguageModelProviderOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IPolicyDocumentRepository, InMemoryPolicyDocumentRepository>();
        services.AddSingleton<IPolicyChunkRepository, InMemoryPolicyChunkRepository>();
        services.AddSingleton<IQuestionResultRepository, InMemoryQuestionResultRepository>();

        services.AddSingleton<IDocumentStorage, FakeDocumentStorage>();
        services.AddSingleton<IDocumentTextExtractor, FakeDocumentTextExtractor>();
        services.AddSingleton<IDocumentChunker, SimpleDocumentChunker>();
        services.AddSingleton<IEmbeddingService, FakeEmbeddingService>();
        services.AddSingleton<IPolicySearchService, InMemoryPolicySearchService>();
        services.AddSingleton<ILanguageModelService>(CreateConfiguredLanguageModelService);
        services.TryAddSingleton<IGroundedAnswerProposalValidator, GroundedAnswerProposalValidator>();
        services.TryAddSingleton<IEvidenceSelectionResponseProvider, UnavailableEvidenceSelectionResponseProvider>();
        services.TryAddSingleton<IEvidenceSelectionExecutionPlan, DisabledEvidenceSelectionExecutionPlan>();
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
        services.AddScoped<EvidenceSelectionQuestionService>();
        services.AddScoped<DocumentIngestionService>();

        return services;
    }

    public static bool IsConfiguredLanguageModelProviderRegistration(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(ILanguageModelService) &&
        descriptor.ImplementationFactory?.Method == ((Func<IServiceProvider, ILanguageModelService>)CreateConfiguredLanguageModelService).Method;

    /// <summary>
    /// Installs the existing bounded local selection transport for an explicitly configured host.
    /// The default API registration intentionally leaves the provider unavailable.
    /// </summary>
    public static IServiceCollection AddLocalOllamaEvidenceSelectionProvider(
        this IServiceCollection services,
        LocalOllamaEvidenceSelectionProviderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        services.AddSingleton(options);
        services.AddSingleton<LocalPolicyEvidenceSelectionService>();
        services.Replace(ServiceDescriptor.Singleton<IEvidenceSelectionResponseProvider,
            LocalOllamaEvidenceSelectionResponseProvider>());
        return services;
    }

    /// <summary>Registers the C191 local provider only after an explicit, source-bound plan is validated.</summary>
    public static IServiceCollection AddC191LiveOllamaEvidenceSelection(
        this IServiceCollection services,
        C191LiveEvidenceSelectionHostOptions hostOptions)
    {
        ArgumentNullException.ThrowIfNull(hostOptions);
        services.Replace(ServiceDescriptor.Singleton<IEvidenceSelectionExecutionPlan>(
            new C191EvidenceSelectionExecutionPlan(hostOptions.Plan)));
        services.AddSingleton<IOllamaGenerationRequestLedger>(_ => new OllamaGenerationRequestLedger(
            hostOptions.LedgerPath, hostOptions.PlanSha256, hostOptions.Plan.ModelName,
            hostOptions.Plan.ConfiguredModelDigest, hostOptions.Plan.RunId,
            "healthcarepolicycopilot.c191-ollama-request-ledger.v1"));
        services.Replace(ServiceDescriptor.Singleton<Microsoft.SemanticKernel.ChatCompletion.IChatCompletionService>(sp =>
            new OllamaLocalChatCompletionService(new OllamaLocalChatCompletionOptions(
                hostOptions.OllamaEndpoint, hostOptions.Plan.ModelName, hostOptions.Plan.ConfiguredModelDigest,
                ContextSizeLimitTokens: 4096, MaximumOutputTokens: 256, RequestTimeoutSeconds: 300),
                sp.GetRequiredService<IOllamaGenerationRequestLedger>())));
        services.AddLocalOllamaEvidenceSelectionProvider(new LocalOllamaEvidenceSelectionProviderOptions(
            hostOptions.Plan.ModelName, ContextSizeLimitTokens: 4096, MaximumOutputTokens: 256,
            PlanObservedManifestDigest: hostOptions.Plan.ObservedManifestDigest));
        return services;
    }

    private static ILanguageModelService CreateConfiguredLanguageModelService(IServiceProvider serviceProvider)
    {
        var provider = serviceProvider.GetRequiredService<IOptions<LanguageModelProviderOptions>>().Value.Provider;
        return provider switch
        {
            "Deterministic" => ActivatorUtilities.CreateInstance<DeterministicGroundedLanguageModelService>(serviceProvider),
            "SemanticKernel" => ActivatorUtilities.CreateInstance<SemanticKernelGroundedLanguageModelService>(serviceProvider),
            _ => throw new OptionsValidationException(Options.DefaultName, typeof(LanguageModelProviderOptions),
                [$"Unsupported language-model provider '{provider}'."])
        };
    }
}
