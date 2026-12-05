using System.Diagnostics;
using System.Text.RegularExpressions;
using FluentValidation;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.Validation;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Models;

namespace PolicyCopilot.Application.UseCases;

/// <summary>Application-owned, opt-in evidence-selection orchestration. This path never accepts model prose.</summary>
public sealed class EvidenceSelectionQuestionService
{
    private const string Refusal = "No governing-policy answer was produced. The recommendation remains pending human review.";
    private const int MaximumRetrievedEvidence = 20;
    private static readonly Regex SafeMetadata = new("^[A-Za-z0-9._:/-]{1,128}$", RegexOptions.CultureInvariant);

    private readonly IValidator<EvaluatePolicyQuestionRequest> _validator;
    private readonly IPolicySearchService _search;
    private readonly IGroundedAnswerProposalValidator _proposalValidator;
    private readonly IEvidenceSelectionResponseProvider _selectionProvider;
    private readonly IRecommendationService _recommendations;
    private readonly IHumanReviewService _reviews;
    private readonly IQuestionResultRepository _results;
    private readonly IUsageCostCalculator _costs;
    private readonly IAuditService _audit;
    private readonly IClock _clock;
    private readonly IEvidenceSelectionExecutionPlan _executionPlan;

    public EvidenceSelectionQuestionService(
        IValidator<EvaluatePolicyQuestionRequest> validator,
        IPolicySearchService search,
        IGroundedAnswerProposalValidator proposalValidator,
        IEvidenceSelectionResponseProvider selectionProvider,
        IRecommendationService recommendations,
        IHumanReviewService reviews,
        IQuestionResultRepository results,
        IUsageCostCalculator costs,
        IAuditService audit,
        IClock clock,
        IEvidenceSelectionExecutionPlan executionPlan)
    {
        _validator = validator;
        _search = search;
        _proposalValidator = proposalValidator;
        _selectionProvider = selectionProvider;
        _recommendations = recommendations;
        _reviews = reviews;
        _results = results;
        _costs = costs;
        _audit = audit;
        _clock = clock;
        _executionPlan = executionPlan;
    }

    public async Task<EvaluatePolicyQuestionResult> EvaluateAsync(
        EvaluatePolicyQuestionRequest request,
        bool explicitlyAuthorized,
        CancellationToken cancellationToken)
    {
        var authorization = _executionPlan.Authorize(explicitlyAuthorized, request);
        if (!authorization.Authorized || string.IsNullOrWhiteSpace(authorization.ExecutionCaseId))
            throw new EvidenceSelectionAuthorizationRequiredException();
        await _validator.ValidateAndThrowAsync(request, cancellationToken);

        var correlationId = string.IsNullOrWhiteSpace(request.CorrelationId)
            ? Guid.NewGuid().ToString("N")
            : request.CorrelationId;
        var total = Stopwatch.StartNew();
        var question = new PolicyQuestion(Guid.NewGuid(), request.Question.Trim(), _clock.UtcNow,
            request.UserId, correlationId);
        await AuditAsync("QuestionSubmitted", question, "Question accepted for gated synthetic evidence selection.", cancellationToken);

        var retrievalTimer = Stopwatch.StartNew();
        var retrieved = await _search.SearchAsync(new PolicySearchRequest(question.Question,
            request.Jurisdiction, request.PlanType, MaximumRetrievedEvidence), cancellationToken);
        retrievalTimer.Stop();
        await AuditAsync("RetrievalCompleted", question,
            $"RetrievedChunkCount={retrieved.Count}; EvidenceSelectionPath=true", cancellationToken);

        var asOf = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var traceRetrieval = retrieved.Select(hit => ToRetrievalTrace(hit, request, asOf)).ToArray();
        var failure = string.Empty;
        var providerResponse = default(EvidenceSelectionProviderResponse);
        var selectedIds = Array.Empty<string>();
        IReadOnlyList<PolicySearchResult> selectedEvidence = [];
        IReadOnlyList<PolicySearchResult> applicableEvidence = [];
        IReadOnlyList<EvidenceSelectionCandidate> candidates = [];
        GroundedAnswerProposalValidationResult? validation = null;
        IReadOnlyList<string> governingIds = [];
        IReadOnlyList<string> supportingIds = [];

        if (retrieved.Count > MaximumRetrievedEvidence)
            failure = "RetrievedEvidenceExceededSelectionContractLimit";
        else if (retrieved.Count == 0)
            failure = "NoEvidenceRetrieved";
        else if (retrieved.Any(hit => !hit.Chunk.IsSyntheticData))
            failure = "ExperimentalPathRequiresExplicitlyClassifiedSyntheticEvidence";
        else if (string.IsNullOrWhiteSpace(request.Jurisdiction) || string.IsNullOrWhiteSpace(request.PlanType))
            failure = "ApplicabilityScopeWasNotSupplied";
        else if (traceRetrieval.Any(item => item.ApplicabilityReason == "UnknownApplicability"))
            failure = "RetrievedEvidenceHasUnknownApplicability";
        else
        {
            applicableEvidence = retrieved.Where(hit => IsApplicable(hit.Chunk, request, asOf)).ToArray();
            if (applicableEvidence.Count == 0)
                failure = "NoApplicableEvidenceRetrieved";
            else
            {
                candidates = applicableEvidence.Select((hit, index) =>
                    new EvidenceSelectionCandidate($"E{index + 1}", hit)).ToArray();
                var providerTimer = Stopwatch.StartNew();
                try
                {
                    providerResponse = await _selectionProvider.SelectAsync(new EvidenceSelectionProviderRequest(
                        authorization.ExecutionCaseId!, correlationId, question.Question, candidates, asOf,
                        request.Jurisdiction, request.PlanType, request.MemberConditions), cancellationToken);
                    providerTimer.Stop();
                    var validationFailure = ValidateProviderResponse(providerResponse, candidates);
                    if (validationFailure is null && providerResponse.ResponseOrigin == "LiveProviderResponse" &&
                        (string.IsNullOrWhiteSpace(providerResponse.ProviderRequestId) ||
                         _selectionProvider is not IEvidenceSelectionPipelineReceiptWriter))
                        validationFailure = "DurableRequestLedgerReceiptProtectionUnavailable";
                    if (validationFailure is not null)
                    {
                        failure = validationFailure;
                    }
                    else
                    {
                        selectedIds = providerResponse!.SelectedEvidenceIds.ToArray();
                        var byEvidenceId = candidates.ToDictionary(candidate => candidate.EvidenceId,
                            candidate => candidate.Evidence, StringComparer.Ordinal);
                        selectedEvidence = selectedIds.Select(id => byEvidenceId[id]).ToArray();
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (EvidenceSelectionProviderUnavailableException)
                {
                    providerTimer.Stop();
                    failure = "ProviderUnavailableOrAuthorizationExhausted";
                }
                catch (Exception)
                {
                    providerTimer.Stop();
                    failure = "EvidenceSelectionProviderFailedWithoutFallback";
                }

                if (providerResponse is null && string.IsNullOrEmpty(failure))
                    failure = "EvidenceSelectionProviderReturnedNoResponse";
                if (providerResponse is not null && string.IsNullOrEmpty(failure))
                {
                    var context = new GroundedAnswerValidationContext(question.Question, asOf,
                        request.Jurisdiction, request.PlanType, applicableEvidence, request.MemberConditions);
                    var initialProposal = GroundedAnswerProposalComposer.ComposeFromEvidenceSelection(selectedEvidence);
                    var initialValidation = _proposalValidator.Validate(initialProposal, context);
                    if (initialValidation.Disposition == GroundedProposalValidationDisposition.UnresolvedConflict)
                    {
                        validation = initialValidation;
                    }
                    else
                    {
                        var exclusions = QuestionScopedEvidenceResolver.ResolveSupersededPassages(
                            selectedEvidence, initialValidation);
                        var resolvedProposal = GroundedAnswerProposalComposer.ComposeFromResolvedEvidence(
                            selectedEvidence, exclusions);
                        validation = _proposalValidator.Validate(resolvedProposal, context);
                        governingIds = exclusions.Count == 0
                            ? selectedEvidence.Select(hit => hit.Chunk.Id).ToArray()
                            : selectedEvidence.Where(hit => !exclusions.ContainsKey(hit.Chunk.Id))
                                .Select(hit => hit.Chunk.Id).Concat(initialValidation.PrecedenceFindings
                                    .Where(finding => exclusions.ContainsKey(finding.SupersededEvidenceChunkId))
                                    .Select(finding => finding.SupersedingEvidenceChunkId))
                                .Distinct(StringComparer.Ordinal).ToArray();
                        supportingIds = initialValidation.PrecedenceFindings
                            .Where(finding => exclusions.ContainsKey(finding.SupersededEvidenceChunkId))
                            .Select(finding => finding.SupersededEvidenceChunkId)
                            .Distinct(StringComparer.Ordinal).ToArray();
                    }
                }
            }
        }

        var citations = validation?.Citations ?? [];
        var sufficient = validation?.Disposition == GroundedProposalValidationDisposition.Supported;
        if (validation?.Disposition == GroundedProposalValidationDisposition.UnresolvedConflict)
            supportingIds = validation.ConflictFindings.SelectMany(finding =>
                new[] { finding.FirstEvidenceChunkId, finding.SecondEvidenceChunkId }).Distinct(StringComparer.Ordinal).ToArray();
        var answerText = sufficient ? validation!.AcceptedAnswer! : validation?.ApplicationControlledMessage ?? Refusal;
        var missing = validation?.MissingInformation ?? (string.IsNullOrEmpty(failure)
            ? Array.Empty<string>()
            : new[] { "Evidence selection did not complete under the gated local-development requirements." });
        if (!string.IsNullOrEmpty(failure))
            answerText = Refusal;

        var providerName = SafeMetadataOr(providerResponse?.ExecutedProvider ?? _selectionProvider.ProviderName, "Unreported");
        var modelName = providerResponse is null ? "ApplicationComposer" : SafeMetadataOr(providerResponse.ModelName, "Unreported");
        var providerTokensReported = string.IsNullOrEmpty(failure) &&
                                     providerResponse?.ProviderReportedInputTokens is not null &&
                                     providerResponse.ProviderReportedOutputTokens is not null;
        var inputTokens = providerTokensReported ? providerResponse!.ProviderReportedInputTokens!.Value : 0;
        var outputTokens = providerTokensReported ? providerResponse!.ProviderReportedOutputTokens!.Value : 0;
        var tokenKind = providerTokensReported ? TokenUsageKind.ProviderReported : TokenUsageKind.NotReported;
        var modelLatency = providerResponse?.ElapsedMilliseconds is >= 0 and <= 300_000
            ? providerResponse.ElapsedMilliseconds
            : 0;
        var cost = providerTokensReported && providerResponse?.ResponseOrigin == "LiveProviderResponse"
            ? _costs.EstimateCost(modelName, inputTokens, outputTokens)
            : 0m;

        var answer = new GroundedAnswer(question.Id, answerText, citations,
            sufficient ? "ApplicationValidated" : "PendingReview", sufficient, missing,
            "EvidenceSelectionComposer", "application-v1",
            providerResponse?.ContractVersion ?? "hcp-policy-evidence-selection-v1",
            inputTokens, outputTokens, cost, retrievalTimer.ElapsedMilliseconds, modelLatency,
            total.ElapsedMilliseconds)
        {
            ProviderName = providerName,
            TokenUsageKind = tokenKind
        };

        var recommendationDraft = await _recommendations.DraftAsync(question, answer, cancellationToken);
        var receiptWriter = _selectionProvider as IEvidenceSelectionPipelineReceiptWriter;
        var liveReceiptRequired = providerResponse?.ResponseOrigin == "LiveProviderResponse";
        var pipelineReceiptRequired = liveReceiptRequired ||
                                      (providerResponse?.ProviderRequestId is not null && receiptWriter is not null);
        var reviewToCreate = pipelineReceiptRequired
            ? CreateReceiptPendingReview(recommendationDraft)
            : recommendationDraft with { ReviewStatus = ReviewStatus.Pending };
        AuthorizationRecommendation? storedReview = null;
        try
        {
            var createdReview = await _reviews.CreatePendingReviewAsync(reviewToCreate, correlationId, cancellationToken);
            storedReview = await _reviews.GetByIdAsync(createdReview.Id, cancellationToken);
            if (storedReview is null)
                failure = "ReviewRecordCouldNotBeVerified";
        }
        catch (Exception)
        {
            failure = "ReviewRecordCreationFailed";
        }
        await AuditAsync("RecommendationCreated", question,
            $"ReviewRecordCreated={storedReview is not null}; ReviewStatus={storedReview?.ReviewStatus.ToString() ?? "Unavailable"}; EvidenceSelectionPath=true",
            cancellationToken);

        var requestLedgerReceipt = providerResponse is null ? "NoGenerationRequest" :
            providerResponse.ResponseOrigin == "HistoricalResponseReplay" ? "HistoricalReplayNotReattached" :
            providerResponse.ResponseOrigin == "TestDouble" ? "TestDoubleNotApplicable" : "MissingRequestLedgerId";
        if (providerResponse?.ProviderRequestId is not null && receiptWriter is not null)
        {
            try
            {
                var persistence = (_reviews as IReviewRecordPersistenceInfo)?.PersistenceDescription ??
                    "repository-managed; persistence not declared";
                receiptWriter.AttachPipelineResult(providerResponse, new EvidenceSelectionPipelineReceipt(
                    providerResponse.ContractVersion, providerResponse.ResponseOrigin,
                    selectedEvidence.Select(hit => hit.Chunk.Id).ToArray(), governingIds, supportingIds,
                    validation?.Disposition.ToString(), validation?.Reasons.Select(reason => reason.ToString()).ToArray() ?? [],
                    citations.Select(citation => citation.ChunkId).ToArray(),
                    string.IsNullOrEmpty(failure) ? null : BoundReason(failure), storedReview?.Id,
                    storedReview?.ReviewStatus.ToString(), persistence));
                requestLedgerReceipt = "Attached";
                if (storedReview is not null && string.IsNullOrEmpty(failure))
                {
                    storedReview = await _reviews.UpdatePendingReviewAsync(storedReview.Id,
                        recommendationDraft with { ReviewStatus = ReviewStatus.Pending }, cancellationToken);
                }
            }
            catch (Exception)
            {
                requestLedgerReceipt = "AttachFailed";
                failure = "RequestLedgerPipelineReceiptFailed";
            }
        }
        else if (liveReceiptRequired)
        {
            failure = "DurableRequestLedgerReceiptProtectionUnavailable";
        }

        if (!string.IsNullOrEmpty(failure) && sufficient)
        {
            sufficient = false;
            answerText = failure == "RequestLedgerPipelineReceiptFailed"
                ? "The application could not persist its execution receipt. No answer is returned; review remains pending."
                : Refusal;
            citations = [];
            missing = ["The evidence-selection pipeline did not complete all required authorization, ledger, and review steps."];
            answer = answer with
            {
                Answer = answerText,
                Citations = citations,
                SufficientEvidence = false,
                Confidence = "PendingReview",
                MissingInformation = missing
            };
        }

        total.Stop();
        answer = answer with { TotalLatencyMilliseconds = total.ElapsedMilliseconds };
        var telemetry = new UsageTelemetry(correlationId,
            Activity.Current?.TraceId.ToString() ?? correlationId,
            answer.ModelName, answer.ModelVersion, answer.PromptVersion, inputTokens, outputTokens, cost,
            retrieved.Count, answer.RetrievalLatencyMilliseconds, answer.ModelLatencyMilliseconds,
            answer.TotalLatencyMilliseconds, true, sufficient)
        {
            ProviderName = providerName,
            TokenUsageKind = tokenKind
        };

        if (validation is not null && string.IsNullOrEmpty(failure))
            failure = sufficient ? string.Empty : string.Join(",", validation.Reasons.Select(reason => reason.ToString()));
        var trace = new EvidenceSelectionApplicationTrace(
            SafeMetadataOr(_search.GetType().Name, "Unreported"), asOf,
            SafeMetadataOr(request.Jurisdiction, "Unreported"), SafeMetadataOr(request.PlanType, "Unreported"),
            SafeMetadataOr(providerResponse?.ConfiguredProvider, _selectionProvider.ProviderName),
            providerResponse is null ? null : SafeMetadataOr(providerResponse.ExecutedProvider, "Unrecognized"),
            providerResponse is null ? null : SafeMetadataOr(providerResponse.ModelName, "Unreported"),
            providerResponse?.ObservedModelIdentity is null ? null : SafeMetadataOr(providerResponse.ObservedModelIdentity, "Unreported"),
            SafeMetadataOr(providerResponse?.ContractVersion, "hcp-policy-evidence-selection-v1"),
            providerResponse is null ? (failure.Contains("Replay", StringComparison.Ordinal) ? "HistoricalResponseReplay" : "NoProviderResponse")
                : SafeResponseOrigin(providerResponse.ResponseOrigin),
            traceRetrieval,
            selectedEvidence.Select(hit => hit.Chunk.Id).ToArray(),
            governingIds,
            supportingIds,
            validation?.Disposition,
            validation?.Reasons ?? [],
            validation?.ApplicabilityFindings ?? [],
            validation?.PrecedenceFindings ?? [],
            citations,
            providerResponse?.ProviderReportedInputTokens is >= 0 and <= 4096
                ? providerResponse.ProviderReportedInputTokens : null,
            providerResponse?.ProviderReportedOutputTokens is >= 0 and <= 256
                ? providerResponse.ProviderReportedOutputTokens : null,
            providerResponse?.ElapsedMilliseconds is >= 0 and <= 300_000
                ? providerResponse.ElapsedMilliseconds : null,
            providerResponse?.ProviderRequestId is not null && IsSafeMetadata(providerResponse.ProviderRequestId)
                ? providerResponse.ProviderRequestId : null,
            requestLedgerReceipt,
            storedReview is not null,
            storedReview?.Id,
            storedReview?.ReviewStatus.ToString(),
            (_reviews as IReviewRecordPersistenceInfo)?.PersistenceDescription ?? "repository-managed; persistence not declared",
            string.IsNullOrEmpty(failure) ? null : BoundReason(failure),
            providerResponse?.ConfiguredModelIdentity is null ? null : SafeMetadataOr(providerResponse.ConfiguredModelIdentity, "Unreported"),
            providerResponse?.PlanObservedManifestDigest is null ? null : SafeMetadataOr(providerResponse.PlanObservedManifestDigest, "Unreported"),
            providerResponse?.CryptographicExecutionBinding is null ? null : SafeMetadataOr(providerResponse.CryptographicExecutionBinding, "Unreported"));

        var result = new EvaluatePolicyQuestionResult(question, answer, storedReview, telemetry)
        {
            EvidenceSelectionTrace = trace
        };
        await _results.SaveAsync(result, cancellationToken);
        await AuditAsync(sufficient ? "EvidenceSelectionAnswerValidated" : "EvidenceSelectionAbstained",
            question, $"ValidationDisposition={validation?.Disposition.ToString() ?? "NotRun"}; ProviderResponse={(providerResponse is null ? "NotObserved" : "Observed")}; ReviewRecordCreated={storedReview is not null}", cancellationToken);
        return result;
    }

    private async Task AuditAsync(string action, PolicyQuestion question, string details, CancellationToken cancellationToken) =>
        await _audit.RecordAsync(new AuditEntry(Guid.NewGuid(), question.CorrelationId, action,
            "PolicyQuestion", question.Id.ToString(), "evidence-selection-application", "System",
            _clock.UtcNow, details), cancellationToken);

    private static AuthorizationRecommendation CreateReceiptPendingReview(
        AuthorizationRecommendation recommendation) => recommendation with
    {
        Summary = "Recommendation withheld until the durable execution receipt is attached.",
        Recommendation = "DRAFT ONLY — do not act on an unverified evidence-selection result; obtain human review.",
        SupportingCitations = [],
        MissingInformation = ["The durable evidence-selection receipt has not yet been attached."],
        RiskFlags = recommendation.RiskFlags.Concat(["ExecutionReceiptPending"]).Distinct(StringComparer.Ordinal).ToArray(),
        ReviewStatus = ReviewStatus.Pending,
        ReviewedAt = null,
        ReviewerId = null,
        ReviewerRole = null,
        ReviewerComments = null
    };

    private static EvidenceSelectionRetrievalTrace ToRetrievalTrace(
        PolicySearchResult hit,
        EvaluatePolicyQuestionRequest request,
        DateOnly asOf)
    {
        var reason = ApplicabilityReason(hit.Chunk, request, asOf);
        return new EvidenceSelectionRetrievalTrace(hit.Chunk.Id, hit.Chunk.PolicyDocumentId,
            hit.Chunk.DocumentTitle, hit.Score, reason is null, reason, hit.Chunk.IsSyntheticData);
    }

    private static string? ApplicabilityReason(PolicyCopilot.Domain.Models.PolicyChunk chunk,
        EvaluatePolicyQuestionRequest request, DateOnly asOf)
    {
        if (chunk.EffectiveDate is null || string.IsNullOrWhiteSpace(chunk.Jurisdiction) ||
            string.IsNullOrWhiteSpace(chunk.PlanType))
            return "UnknownApplicability";
        if ((chunk.EffectiveDate is not null && chunk.EffectiveDate > asOf) ||
            (chunk.ExpirationDate is not null && chunk.ExpirationDate < asOf))
            return "OutsideEffectiveDate";
        if (!string.IsNullOrWhiteSpace(request.Jurisdiction) &&
            !string.Equals(chunk.Jurisdiction, request.Jurisdiction, StringComparison.OrdinalIgnoreCase))
            return "JurisdictionMismatch";
        if (!string.IsNullOrWhiteSpace(request.PlanType) &&
            !string.Equals(chunk.PlanType, request.PlanType, StringComparison.OrdinalIgnoreCase))
            return "PlanMismatch";
        return null;
    }

    private static bool IsApplicable(PolicyCopilot.Domain.Models.PolicyChunk chunk,
        EvaluatePolicyQuestionRequest request, DateOnly asOf) =>
        ApplicabilityReason(chunk, request, asOf) is null;

    private static string? ValidateProviderResponse(EvidenceSelectionProviderResponse response,
        IReadOnlyList<EvidenceSelectionCandidate> candidates)
    {
        if (response is null || response.SelectedEvidenceIds is null || response.SelectedEvidenceIds.Count > MaximumRetrievedEvidence ||
            response.SelectedEvidenceIds.Any(string.IsNullOrWhiteSpace) ||
            response.SelectedEvidenceIds.Distinct(StringComparer.Ordinal).Count() != response.SelectedEvidenceIds.Count ||
            response.SelectedEvidenceIds.Any(id => !candidates.Any(candidate =>
                string.Equals(candidate.EvidenceId, id, StringComparison.Ordinal))))
            return "SelectionResponseRejectedWithoutRepairOrFallback";
        if (!IsSafeMetadata(response.ConfiguredProvider) || !IsSafeMetadata(response.ExecutedProvider) ||
            !IsSafeMetadata(response.ModelName) || !IsSafeMetadata(response.ContractVersion) ||
            (response.ObservedModelIdentity is not null && !IsSafeMetadata(response.ObservedModelIdentity)) ||
            (response.ProviderRequestId is not null && !IsSafeMetadata(response.ProviderRequestId)) ||
            response.ResponseOrigin is not ("LiveProviderResponse" or "HistoricalResponseReplay" or "TestDouble") ||
            response.ElapsedMilliseconds is < 0 or > 300_000 ||
            response.ProviderReportedInputTokens is < 0 or > 4096 ||
            response.ProviderReportedOutputTokens is < 0 or > 256)
            return "ProviderMetadataRejected";
        return null;
    }

    private static bool IsSafeMetadata(string? value) => value is not null && SafeMetadata.IsMatch(value);

    private static string SafeMetadataOr(string? value, string fallback) => IsSafeMetadata(value) ? value! : fallback;

    private static string SafeResponseOrigin(string value) => value is
        "LiveProviderResponse" or "HistoricalResponseReplay" or "TestDouble" ? value : "Unrecognized";

    private static string BoundReason(string value) => value.Length <= 160 ? value : value[..160];
}

public sealed class EvidenceSelectionAuthorizationRequiredException()
    : Exception("Explicit per-request evidence-selection authorization is required.");
