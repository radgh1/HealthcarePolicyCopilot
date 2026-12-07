using Microsoft.Extensions.Options;

namespace PolicyCopilot.Infrastructure.Configuration;

public sealed class LanguageModelProviderOptionsValidator : IValidateOptions<LanguageModelProviderOptions>
{
    public ValidateOptionsResult Validate(string? name, LanguageModelProviderOptions options)
    {
        var errors = new List<string>();
        if (options.Provider is not ("Deterministic" or "SemanticKernel"))
            errors.Add("LanguageModel:Provider must be Deterministic or SemanticKernel.");
        if (options.LiveInferenceEnabled)
            errors.Add("Live inference is disabled in this foundation and cannot be enabled by configuration.");

        if (options.Provider == "SemanticKernel")
        {
            var connector = options.SemanticKernel;
            if (connector.ConnectorType is not ("OpenAI" or "AzureOpenAI"))
                errors.Add("LanguageModel:SemanticKernel:ConnectorType must be OpenAI or AzureOpenAI.");
            if (!Uri.TryCreate(connector.Endpoint, UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttps)
                errors.Add("LanguageModel:SemanticKernel:Endpoint must be an absolute HTTPS endpoint.");
            if (string.IsNullOrWhiteSpace(connector.ModelOrDeploymentId) || connector.ModelOrDeploymentId.Length > 128)
                errors.Add("LanguageModel:SemanticKernel:ModelOrDeploymentId must contain 1 to 128 characters.");
            if (connector.RequestTimeoutSeconds is < 1 or > 120)
                errors.Add("LanguageModel:SemanticKernel:RequestTimeoutSeconds must be between 1 and 120.");
            if (connector.MaximumOutputTokens is < 1 or > 8192)
                errors.Add("LanguageModel:SemanticKernel:MaximumOutputTokens must be between 1 and 8192.");
            if (connector.ContextSizeLimitTokens is < 256 or > 131072 ||
                connector.ContextSizeLimitTokens <= connector.MaximumOutputTokens)
                errors.Add("LanguageModel:SemanticKernel:ContextSizeLimitTokens must exceed the output limit and be between 256 and 131072.");
            if (connector.CredentialSource is not ("EnvironmentVariable" or "ManagedIdentity" or "None"))
                errors.Add("LanguageModel:SemanticKernel:CredentialSource must be EnvironmentVariable, ManagedIdentity, or None.");
            if (connector.CredentialSource == "EnvironmentVariable" &&
                (string.IsNullOrWhiteSpace(connector.CredentialReference) || connector.CredentialReference.Length > 128 ||
                 !connector.CredentialReference.All(character => char.IsAsciiLetterOrDigit(character) || character == '_')))
                errors.Add("LanguageModel:SemanticKernel:CredentialReference must be an environment-variable name, not a credential value.");
            if (connector.CredentialSource != "EnvironmentVariable" && !string.IsNullOrEmpty(connector.CredentialReference))
                errors.Add("CredentialReference is only accepted when CredentialSource is EnvironmentVariable.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
