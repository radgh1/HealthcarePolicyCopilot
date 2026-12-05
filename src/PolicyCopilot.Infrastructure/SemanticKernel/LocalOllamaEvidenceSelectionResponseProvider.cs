using Microsoft.SemanticKernel.ChatCompletion;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;

namespace PolicyCopilot.Infrastructure.SemanticKernel;

public sealed record LocalOllamaEvidenceSelectionProviderOptions(
    string ModelName,
    int ContextSizeLimitTokens = 4096,
    int MaximumOutputTokens = 256,
    string? PlanObservedManifestDigest = null);

/// <summary>
/// Adapts the reusable application request to the existing bounded local selection contract and
/// IChatCompletionService transport. The host must explicitly register the protected connector/ledger.
/// </summary>
public sealed class LocalOllamaEvidenceSelectionResponseProvider : IEvidenceSelectionResponseProvider,
    IEvidenceSelectionPipelineReceiptWriter
{
    private readonly LocalPolicyEvidenceSelectionService _selection;
    private readonly IChatCompletionService _chat;
    private readonly LocalOllamaEvidenceSelectionProviderOptions _options;
    private readonly IOllamaGenerationRequestLedger _ledger;

    public LocalOllamaEvidenceSelectionResponseProvider(
        LocalPolicyEvidenceSelectionService selection,
        IChatCompletionService chat,
        LocalOllamaEvidenceSelectionProviderOptions options,
        IOllamaGenerationRequestLedger ledger)
    {
        _selection = selection;
        _chat = chat;
        _options = options;
        _ledger = ledger;
        if (string.IsNullOrWhiteSpace(options.ModelName) || options.ModelName.Length > 128 ||
            options.ContextSizeLimitTokens != 4096 || options.MaximumOutputTokens is < 1 or > 256)
            throw new ArgumentException("The local selection provider must use the bounded C187 contract limits.", nameof(options));
    }

    public string ProviderName => "OllamaLocal";

    public async Task<EvidenceSelectionProviderResponse> SelectAsync(
        EvidenceSelectionProviderRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var context = new LocalPilotApplicabilityContext(request.EvaluationDate, request.Jurisdiction,
                request.PlanType, request.MemberConditions);
            var prompt = _selection.PreparePrompt(request.Question,
                request.Candidates.Select(candidate => candidate.Evidence).ToArray(), context,
                _options.ModelName, _options.ContextSizeLimitTokens, _options.MaximumOutputTokens);
            var execution = await _selection.GenerateAsync(request.ExecutionId, prompt, _chat, cancellationToken)
                .ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(execution.PilotRequestId))
                throw new InvalidOperationException("The bounded transport did not return its durable request identifier.");
            return new EvidenceSelectionProviderResponse(execution.SelectedEvidenceIds,
                "OllamaLocal", "OllamaLocal", _options.ModelName,
                execution.ProviderReportedModelName, prompt.ContractVersion,
                "LiveProviderResponse", execution.ProviderReportedPromptTokens,
                execution.ProviderReportedOutputTokens, Math.Max(0, (long)execution.ChatCompletionElapsedMilliseconds),
                execution.PilotRequestId, _options.ModelName, _options.PlanObservedManifestDigest,
                "Unavailable");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new EvidenceSelectionProviderUnavailableException(
                "The bounded local provider or its durable request authorization failed; no fallback or retry was attempted.",
                exception);
        }
    }

    public void AttachPipelineResult(EvidenceSelectionProviderResponse response, EvidenceSelectionPipelineReceipt receipt)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(receipt);
        if (string.IsNullOrWhiteSpace(response.ProviderRequestId))
            throw new InvalidOperationException("A live local response is missing its durable request identifier.");
        _ledger.AttachPipelineResult(response.ProviderRequestId, receipt);
    }
}
