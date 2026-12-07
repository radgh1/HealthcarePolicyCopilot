namespace PolicyCopilot.Infrastructure.Configuration;

public sealed class LanguageModelProviderOptions
{
    public const string SectionName = "LanguageModel";
    public string Provider { get; set; } = "Deterministic";
    public bool LiveInferenceEnabled { get; set; }
    public SemanticKernelConnectorOptions SemanticKernel { get; set; } = new();
}

public sealed class SemanticKernelConnectorOptions
{
    public string ConnectorType { get; set; } = "";
    public string Endpoint { get; set; } = "";
    public string ModelOrDeploymentId { get; set; } = "";
    public int RequestTimeoutSeconds { get; set; } = 30;
    public int MaximumOutputTokens { get; set; } = 512;
    public int ContextSizeLimitTokens { get; set; } = 8192;
    public string CredentialSource { get; set; } = "";
    public string CredentialReference { get; set; } = "";
}
