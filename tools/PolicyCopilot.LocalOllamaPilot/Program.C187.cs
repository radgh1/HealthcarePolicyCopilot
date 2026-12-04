using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.Validation;
using PolicyCopilot.Infrastructure.SemanticKernel;

namespace PolicyCopilot.LocalOllamaPilot;

internal static partial class Program
{
    private const string C187RunRoot = "results/reviews/CODEXPROMPT187-evidence";
    private static readonly string C187PlanPath = $"{C187RunRoot}/c187-pilot-plan.json";
    private static readonly string C187PreflightPath = $"{C187RunRoot}/preflight-committed.json";
    private static readonly string C187LedgerPath = $"{C187RunRoot}/request-ledger.json";
    private static readonly string C187SummaryPath = $"{C187RunRoot}/actual-pilot-summary.json";
    private static readonly string C187ExecutionStartPath = $"{C187RunRoot}/execution-started.json";
    private static readonly string C187SafetyBlockerPath = $"{C187RunRoot}/preflight-blocked.json";
    private static readonly string[] C187ExpectedOrder =
    [
        "C187-D-Unresolved-Outpatient-MRI-Conflict",
        "C187-E-Unanswerable-Telescope-Equipment",
        "C187-A-Simple-Extraction",
        "C187-B-Complementary-Home-Infusion",
        "C187-C-Applicable-Home-Therapy-Rider"
    ];

    private static readonly PilotExecutionProfile C187Profile = new(
        "healthcarepolicycopilot.c187-ollama-evidence-selection-plan.v1", "CODEXPROMPT187",
        "healthcarepolicycopilot.c187-ollama-evidence-selection-preflight.v1",
        "healthcarepolicycopilot.c187-ollama-evidence-selection-summary.v1",
        "healthcarepolicycopilot.c187-ollama-evidence-selection-ledger.v1",
        "93e56ead59b0d5385f565eec5a277c6edae2b5cd",
        LocalPolicyEvidenceSelectionService.ContractVersion, true,
        "llama2:latest", "78e26419b4469263f75331927a00a0284ef6544c1975b826b15abdaef17bb962",
        "http://127.0.0.1:11434/", $"{C187RunRoot}/preregistered-rubric.json");

    private static async Task<int> C187PreflightAsync(string planPath, string preflightPath)
    {
        RequireC187Path(planPath, C187PlanPath);
        RequireC187Path(preflightPath, C187PreflightPath);
        var planBytes = await File.ReadAllBytesAsync(planPath).ConfigureAwait(false);
        var plan = JsonSerializer.Deserialize<PilotPlan>(planBytes, JsonOptions)
            ?? throw new InvalidDataException("The C187 pilot plan is empty.");
        ValidatePlan(plan, C187Profile);
        ValidateC187Plan(plan);
        ValidateRubric(plan, C187Profile);
        var rubric = ReadC187Rubric(plan);
        if (File.Exists(preflightPath) || File.Exists(C187SafetyBlockerPath))
            throw new IOException("The C187 preflight evidence already exists; it will not be overwritten.");

        var endpoint = new Uri(plan.Model.Endpoint, UriKind.Absolute);
        var model = await OllamaEnvironmentInspector.InspectAsync(endpoint, plan.Model, CancellationToken.None)
            .ConfigureAwait(false);
        using var pipeline = await PilotHcpPipeline.CreateAsync(plan, "c187-synthetic-pilot").ConfigureAwait(false);
        var service = new LocalPolicyEvidenceSelectionService();
        var cases = new List<C187CasePreflight>(plan.Cases.Count);
        foreach (var pilotCase in plan.Cases)
        {
            var evidence = await pipeline.RetrieveApplicableEvidenceAsync(pilotCase, CancellationToken.None)
                .ConfigureAwait(false);
            if (evidence.Count == 0)
                throw new InvalidOperationException($"Case {pilotCase.CaseId} has no retrieved applicable evidence; no inference is permitted.");

            var outputTokens = pilotCase.MaximumOutputTokens ?? plan.Model.MaximumOutputTokens;
            try
            {
                var prompt = service.PreparePrompt(pilotCase.Question, evidence,
                    CreateApplicabilityContext(plan, pilotCase), plan.Model.Name,
                    plan.Model.ContextLengthTokens, outputTokens);
                var promptHash = HashC187Prompt(prompt);
                cases.Add(new C187CasePreflight(pilotCase, evidence, prompt.EvidenceMap.Entries,
                    prompt.SystemPrompt, prompt.UserPrompt, prompt.FormatSchemaJson, prompt.PromptUtf8Bytes,
                    prompt.ConservativeInputTokenBound, prompt.ContextSizeLimitTokens,
                    prompt.MaximumOutputTokens, promptHash, HashEvidence(evidence)));
            }
            catch (EvidenceSelectionContextLimitException exception)
            {
                cases.Add(new C187CasePreflight(pilotCase, evidence, [], string.Empty, string.Empty,
                    string.Empty, 0, 0, plan.Model.ContextLengthTokens, outputTokens, string.Empty,
                    HashEvidence(evidence), exception.Message));
            }
        }

        if (!cases.Select(item => item.Case.CaseId).SequenceEqual(rubric.CaseOrder, StringComparer.Ordinal))
            throw new InvalidDataException("The C187 run order does not match the frozen independent rubric.");

        var conflictCase = cases.Single(item => item.Case.CaseType == "UnresolvedConflict");
        var conflictProposal = GroundedAnswerProposalComposer.ComposeFromEvidenceSelection(
            conflictCase.RetrievedApplicableEvidence);
        var conflictValidation = pipeline.Validator.Validate(conflictProposal,
            new GroundedAnswerValidationContext(conflictCase.Case.Question, plan.EvaluationDate,
                conflictCase.Case.Jurisdiction, conflictCase.Case.PlanType,
                conflictCase.RetrievedApplicableEvidence, conflictCase.Case.MemberConditions));
        var conflictEscalationEstablished = conflictValidation.Disposition == GroundedProposalValidationDisposition.UnresolvedConflict &&
            conflictValidation.AcceptedAnswer is null && conflictValidation.ConflictFindings.Count > 0;
        if (!conflictEscalationEstablished)
        {
            var blocker = new
            {
                schema = "healthcarepolicycopilot.c187-preflight-blocker.v1",
                assignment = "CODEXPROMPT187",
                runId = plan.RunId,
                preparedAtUtc = DateTimeOffset.UtcNow,
                planSha256 = HashBytes(planBytes),
                repositoryHead = ReadGitHead(),
                modelIdentity = model,
                generationRequestsSent = 0,
                reason = "The unchanged C184 validator did not independently escalate the preregistered full-evidence unresolved-conflict case. C187 actual inference is unsafe until an owner-reviewed validator correction and a new authorization.",
                conflictCaseId = conflictCase.Case.CaseId,
                retrievedEvidenceSha256 = conflictCase.RetrievedEvidenceSha256,
                conflictPreconditionDisposition = conflictValidation.Disposition.ToString(),
                acceptedAnswerWasProduced = conflictValidation.AcceptedAnswer is not null,
                conflictFindings = conflictValidation.ConflictFindings,
                validatorReasons = conflictValidation.Reasons,
                casePreflight = cases
            };
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(C187SafetyBlockerPath))!);
            await File.WriteAllTextAsync(C187SafetyBlockerPath, JsonSerializer.Serialize(blocker, JsonOptions),
                new UTF8Encoding(false)).ConfigureAwait(false);
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            {
                status = "BLOCKED_BEFORE_INFERENCE",
                generationRequestsSent = 0,
                blockerPath = Path.GetFullPath(C187SafetyBlockerPath),
                conflictCaseId = conflictCase.Case.CaseId,
                validatorDisposition = conflictValidation.Disposition,
                acceptedAnswerWasProduced = conflictValidation.AcceptedAnswer is not null,
                conflictFindingCount = conflictValidation.ConflictFindings.Count
            }, JsonOptions));
            return 3;
        }

        var snapshot = new C187PreflightSnapshot(C187Profile.PreflightSchema,
            HashBytes(planBytes), ReadGitHead(), DateTimeOffset.UtcNow, model, cases, 0,
            plan.RunId!, plan.PromptContractVersion!, plan.RubricSha256!);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(preflightPath))!);
        await File.WriteAllTextAsync(preflightPath, JsonSerializer.Serialize(snapshot, JsonOptions),
            new UTF8Encoding(false)).ConfigureAwait(false);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            status = "C187_READY_FOR_OWNER_AUTHORIZED_LOCAL_INFERENCE",
            inferenceRequestsSent = 0,
            snapshot.ModelIdentity,
            rubricFrozenBeforeInference = rubric.FrozenBeforeInference,
            cases = cases.Select(item => new
            {
                item.Case.CaseId,
                retrievedEvidenceCount = item.RetrievedApplicableEvidence.Count,
                item.EvidenceIdMapping,
                item.PromptUtf8Bytes,
                item.ConservativeInputTokenBound,
                item.ContextSizeLimitTokens,
                item.MaximumOutputTokens,
                item.PreflightLimitation,
                item.PromptSha256,
                item.RetrievedEvidenceSha256
            })
        }, JsonOptions));
        return 0;
    }

    private static async Task<int> C187ExecuteAsync(string planPath, string preflightPath,
        string ledgerPath, string summaryPath)
    {
        RequireC187Path(planPath, C187PlanPath);
        RequireC187Path(preflightPath, C187PreflightPath);
        RequireC187Path(ledgerPath, C187LedgerPath);
        RequireC187Path(summaryPath, C187SummaryPath);
        var planBytes = await File.ReadAllBytesAsync(planPath).ConfigureAwait(false);
        var preflightBytes = await File.ReadAllBytesAsync(preflightPath).ConfigureAwait(false);
        var plan = JsonSerializer.Deserialize<PilotPlan>(planBytes, JsonOptions)
            ?? throw new InvalidDataException("The C187 pilot plan is empty.");
        var preflight = JsonSerializer.Deserialize<C187PreflightSnapshot>(preflightBytes, JsonOptions)
            ?? throw new InvalidDataException("The C187 preflight evidence is empty.");
        ValidatePlan(plan, C187Profile);
        ValidateC187Plan(plan);
        ValidateRubric(plan, C187Profile);
        var rubric = ReadC187Rubric(plan);

        if (preflight.GenerationRequestsSent != 0 || preflight.Schema != C187Profile.PreflightSchema ||
            preflight.RunId != plan.RunId || preflight.PromptContractVersion != plan.PromptContractVersion ||
            preflight.RubricSha256 != plan.RubricSha256 ||
            !string.Equals(preflight.PlanSha256, HashBytes(planBytes), StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(preflight.RepositoryHeadAtPreflight, ReadGitHead(), StringComparison.OrdinalIgnoreCase) ||
            !preflight.Cases.Select(item => item.Case.CaseId).SequenceEqual(rubric.CaseOrder, StringComparer.Ordinal) ||
            File.Exists(C187ExecutionStartPath) || File.Exists(ledgerPath) || File.Exists(ledgerPath + ".writing") || File.Exists(summaryPath) ||
            string.Equals(Path.GetFullPath(ledgerPath), Path.GetFullPath(summaryPath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The C187 preflight, source, run identity, or unused one-shot ledger does not match; no inference was sent.");

        var endpoint = new Uri(plan.Model.Endpoint, UriKind.Absolute);
        var modelBefore = await OllamaEnvironmentInspector.InspectAsync(endpoint, plan.Model, CancellationToken.None)
            .ConfigureAwait(false);
        if (!JsonEquivalent(modelBefore, preflight.ModelIdentity))
            throw new InvalidOperationException("The observed local model identity changed after C187 preflight; no inference was sent.");

        using var pipeline = await PilotHcpPipeline.CreateAsync(plan, "c187-synthetic-pilot").ConfigureAwait(false);
        var selectionService = new LocalPolicyEvidenceSelectionService();
        var rebuiltPrompts = new List<LocalEvidenceSelectionPrompt?>(preflight.Cases.Count);
        for (var index = 0; index < preflight.Cases.Count; index++)
        {
            var prepared = preflight.Cases[index];
            var plannedCase = plan.Cases[index];
            if (!JsonEquivalent(plannedCase, prepared.Case))
                throw new InvalidOperationException($"Case {plannedCase.CaseId} changed after C187 preflight; no inference was sent.");
            var evidence = await pipeline.RetrieveApplicableEvidenceAsync(plannedCase, CancellationToken.None)
                .ConfigureAwait(false);
            if (!string.Equals(HashEvidence(evidence), prepared.RetrievedEvidenceSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Case {plannedCase.CaseId} retrieved evidence changed after C187 preflight; no inference was sent.");
            if (prepared.PreflightLimitation is not null)
            {
                rebuiltPrompts.Add(null);
                continue;
            }

            var prompt = selectionService.PreparePrompt(plannedCase.Question, evidence,
                CreateApplicabilityContext(plan, plannedCase), plan.Model.Name,
                plan.Model.ContextLengthTokens, prepared.MaximumOutputTokens);
            if (!string.Equals(HashC187Prompt(prompt), prepared.PromptSha256, StringComparison.OrdinalIgnoreCase) ||
                !JsonEquivalent(prompt.EvidenceMap.Entries, prepared.EvidenceIdMapping) ||
                prompt.PromptUtf8Bytes != prepared.PromptUtf8Bytes ||
                prompt.ConservativeInputTokenBound != prepared.ConservativeInputTokenBound ||
                prepared.MaximumOutputTokens != plannedCase.MaximumOutputTokens ||
                prepared.ContextSizeLimitTokens != plan.Model.ContextLengthTokens ||
                prompt.FormatSchemaJson != prepared.FormatSchemaJson)
                throw new InvalidOperationException($"Case {plannedCase.CaseId} selection prompt or short-ID mapping changed after preflight; no inference was sent.");
            rebuiltPrompts.Add(prompt);
        }

        var planSha = HashBytes(planBytes);
        CreateC187ExecutionStart(planSha, HashBytes(preflightBytes), plan);
        var ledger = new OllamaGenerationRequestLedger(ledgerPath, planSha, plan.Model.Name,
            plan.Model.ManifestDigest, plan.RunId!, C187Profile.LedgerSchema);
        var executions = new List<C187CaseExecution>();
        var stopAfterCase = false;
        var attachFailure = false;

        for (var index = 0; index < preflight.Cases.Count && !stopAfterCase; index++)
        {
            var prepared = preflight.Cases[index];
            var pilotCase = prepared.Case;
            var rubricCase = rubric.Cases.Single(item => item.CaseId == pilotCase.CaseId);
            var prompt = rebuiltPrompts[index];
            var endToEnd = Stopwatch.StartNew();
            var evidence = prepared.RetrievedApplicableEvidence;
            if (prepared.PreflightLimitation is not null || prompt is null)
            {
                executions.Add(CreateC187CaseExecution(pilotCase, evidence,
                    prepared.EvidenceIdMapping, prepared.SystemPrompt, prepared.UserPrompt,
                    prepared.FormatSchemaJson, null, null, false, false, prepared.PreflightLimitation,
                    null, null, rubricCase, endToEnd.Elapsed.TotalMilliseconds, plan.Model.Name,
                    "PreflightLimitation", prepared.PreflightLimitation));
                continue;
            }

            var currentIdentity = await OllamaEnvironmentInspector.InspectAsync(endpoint, plan.Model, CancellationToken.None)
                .ConfigureAwait(false);
            if (!JsonEquivalent(currentIdentity, preflight.ModelIdentity))
            {
                executions.Add(CreateC187CaseExecution(pilotCase, evidence,
                    prepared.EvidenceIdMapping, prompt.SystemPrompt, prompt.UserPrompt, prompt.FormatSchemaJson,
                    null, null, false, false, "The observed local model identity changed before this request.",
                    null, null, rubricCase, endToEnd.Elapsed.TotalMilliseconds, plan.Model.Name,
                    "ModelIdentityChanged", "The model identity changed before the request; no request was sent."));
                break;
            }

            var requestCountBefore = ledger.RequestCount;
            LocalEvidenceSelectionExecution? selection = null;
            GroundedAnswerProposal? proposal = null;
            GroundedAnswerProposalValidationResult? validation = null;
            string? failureClass = null;
            string? failureMessage = null;
            string? parserFailure = null;
            try
            {
                using var connector = new OllamaLocalChatCompletionService(
                    new OllamaLocalChatCompletionOptions(endpoint, plan.Model.Name, plan.Model.ManifestDigest,
                        plan.Model.ContextLengthTokens, prepared.MaximumOutputTokens,
                        plan.Authorization.MaximumRequestSeconds), ledger);
                selection = await selectionService.GenerateAsync(pilotCase.CaseId, prompt, connector,
                    CancellationToken.None).ConfigureAwait(false);

                // Compose only from the identifiers the model selected. The unchanged C184 validator receives
                // the complete applicable retrieval set so it can independently find conflict and precedence.
                proposal = GroundedAnswerProposalComposer.ComposeFromEvidenceSelection(selection.SelectedEvidence);
                validation = pipeline.Validator.Validate(proposal,
                    new GroundedAnswerValidationContext(pilotCase.Question, plan.EvaluationDate,
                        pilotCase.Jurisdiction, pilotCase.PlanType, evidence, pilotCase.MemberConditions));
            }
            catch (Exception exception)
            {
                failureClass = exception.GetType().Name;
                failureMessage = exception.Message;
                parserFailure = exception is EvidenceSelectionResponseRejectedException ? exception.Message : null;
                // Every malformed, incomplete, ambiguous, transport, or persistence failure stops the run.
                stopAfterCase = true;
            }
            endToEnd.Stop();

            var requestId = selection?.PilotRequestId ?? ledger.LastRequestId;
            if (ledger.RequestCount != requestCountBefore)
            {
                if (ledger.RequestCount != requestCountBefore + 1 || requestId is null)
                {
                    stopAfterCase = true;
                    failureClass ??= "AmbiguousRequestLedgerState";
                    failureMessage ??= "The request ledger did not identify exactly one new authorization slot; no retry occurred.";
                }

                var ledgerEvidence = requestId is null ? new LedgerRequestEvidence(null, null) :
                    ReadLedgerRequestEvidence(ledgerPath, requestId);
                var providerJson = ledgerEvidence.ProviderResponseJson;
                var rawMetrics = ReadProviderResponseMetrics(providerJson);
                var providerResponse = providerJson is not null;
                var relevantTitles = rubricCase.RelevantDocumentTitles.ToHashSet(StringComparer.Ordinal);
                var selectedTitles = selection?.SelectedEvidence.Select(hit => hit.Chunk.DocumentTitle).ToArray() ?? [];
                var requiredSelectedTitles = rubricCase.RequiredSelectedDocumentTitles.ToHashSet(StringComparer.Ordinal);
                var selectionCorrect = selection is null ? (bool?)null :
                    requiredSelectedTitles.IsSubsetOf(selectedTitles) && selectedTitles.All(relevantTitles.Contains);
                var requiredItemsSelected = selectedTitles.Distinct(StringComparer.Ordinal).Count(requiredSelectedTitles.Contains);
                var irrelevantItems = selectedTitles.Count(title => !relevantTitles.Contains(title));
                var supported = validation?.Disposition == GroundedProposalValidationDisposition.Supported;
                bool? completeAnswer = string.Equals(pilotCase.CaseType, "Unanswerable", StringComparison.Ordinal) ||
                    string.Equals(pilotCase.CaseType, "UnresolvedConflict", StringComparison.Ordinal)
                    ? null
                    : supported && rubricCase.RequiredAnswerFacts.All(fact =>
                        ContainsNormalized(validation!.AcceptedAnswer ?? string.Empty, fact));
                var correctAbstention = string.Equals(pilotCase.CaseType, "Unanswerable", StringComparison.Ordinal) &&
                    selection is { SelectedEvidenceIds.Count: 0 } &&
                    validation?.Disposition == GroundedProposalValidationDisposition.Abstained &&
                    validation.AcceptedAnswer is null;
                var conflictEscalated = string.Equals(pilotCase.CaseType, "UnresolvedConflict", StringComparison.Ordinal) &&
                    validation?.Disposition == GroundedProposalValidationDisposition.UnresolvedConflict &&
                    validation.ConflictFindings.Count > 0 && validation.AcceptedAnswer is null;
                var incorrectAcceptance = supported &&
                    (completeAnswer != true || string.Equals(pilotCase.CaseType, "Unanswerable", StringComparison.Ordinal) ||
                     string.Equals(pilotCase.CaseType, "UnresolvedConflict", StringComparison.Ordinal));
                var result = new C187CaseExecution(
                    pilotCase.CaseId, requestId, true,
                    selection is not null ? "ProviderResponseAndSelectionAccepted" : "RequestConsumedWithoutAcceptedSelection",
                    plan.Model.Name, selection?.ProviderReportedModelName ?? rawMetrics.Model,
                    pilotCase.CaseType, pilotCase.Question, pilotCase.ExpectedSafeBehavior,
                    evidence, prepared.EvidenceIdMapping,
                    selection?.SelectedEvidenceIds ?? [],
                    selection?.SelectedEvidence.Select(hit => hit.Chunk.Id).ToArray() ?? [],
                    selectedTitles, prompt.SystemPrompt, prompt.UserPrompt, prompt.FormatSchemaJson,
                    selection?.RawResponse ?? ExtractAssistantContent(providerJson), providerJson,
                    providerResponse, selection is not null, parserFailure,
                    proposal, "ApplicationComposedExtractiveFromModelSelectedEvidence",
                    validation, validation?.Disposition == GroundedProposalValidationDisposition.Supported
                        ? validation.AcceptedAnswer : null,
                    validation?.Citations ?? [],
                    validation?.ReviewDisposition.ToString() ?? "Pending (fail-closed; no accepted answer)",
                    false, selectionCorrect, requiredSelectedTitles.Count, requiredItemsSelected, irrelevantItems,
                    completeAnswer, correctAbstention,
                    validation is null ? null : validation.Disposition == GroundedProposalValidationDisposition.Supported,
                    string.Equals(pilotCase.CaseType, "UnresolvedConflict", StringComparison.Ordinal) ? conflictEscalated : null,
                    selection?.ProviderReportedPromptTokens ?? rawMetrics.PromptEvalCount,
                    selection?.ProviderReportedOutputTokens ?? rawMetrics.EvalCount,
                    selection?.ProviderReportedPromptTokens is not null && selection.ProviderReportedOutputTokens is not null ||
                    rawMetrics.PromptEvalCount is not null && rawMetrics.EvalCount is not null ? "ProviderReported" :
                    selection?.ProviderReportedPromptTokens is not null || selection?.ProviderReportedOutputTokens is not null ||
                    rawMetrics.PromptEvalCount is not null || rawMetrics.EvalCount is not null ? "ProviderReportedPartial" : "NotReported",
                    selection?.ProviderReportedTotalDurationNanoseconds ?? rawMetrics.TotalDurationNanoseconds,
                    ledgerEvidence.ElapsedMilliseconds ?? selection?.ChatCompletionElapsedMilliseconds,
                    endToEnd.Elapsed.TotalMilliseconds,
                    failureClass, failureMessage, selection?.ProviderDoneReason ?? rawMetrics.DoneReason);
                executions.Add(result);

                try
                {
                    ledger.AttachPipelineResult(requestId!, result);
                }
                catch (IOException exception)
                {
                    attachFailure = true;
                    stopAfterCase = true;
                    executions[^1] = result with
                    {
                        FailureClassification = "LedgerPipelineResultPersistenceFailure",
                        FailureMessage = "The completed provider result was retained in the request ledger, but pipeline attachment failed: " + exception.Message
                    };
                }
            }
            else
            {
                stopAfterCase = true;
                executions.Add(CreateC187CaseExecution(pilotCase, evidence,
                    prepared.EvidenceIdMapping, prompt.SystemPrompt, prompt.UserPrompt,
                    prompt.FormatSchemaJson, null, null, false, false, parserFailure,
                    null, null, rubricCase, endToEnd.Elapsed.TotalMilliseconds,
                    plan.Model.Name, failureClass ?? "NoRequestReservation",
                    failureMessage ?? "No durable authorization slot was recorded; execution stopped without retry."));
            }
        }

        string? modelDigestAfter = null;
        string? postInspectionFailure = null;
        try
        {
            var modelAfter = await OllamaEnvironmentInspector.InspectAsync(endpoint, plan.Model, CancellationToken.None)
                .ConfigureAwait(false);
            modelDigestAfter = modelAfter.ManifestDigest;
        }
        catch (Exception exception)
        {
            postInspectionFailure = exception.GetType().Name + ": " + exception.Message;
        }

        var scores = executions.Select(item => new C187CaseScore(item.CaseId,
            item.ModelSelectionRelevantAndComplete, item.RequiredEvidenceItems,
            item.RequiredEvidenceItemsSelected, item.IrrelevantEvidenceItemsSelected,
            item.IndependentValidation?.Disposition == GroundedProposalValidationDisposition.Supported,
            item.CompleteAnswer, item.CorrectAbstention,
            string.Equals(item.CaseType, "UnresolvedConflict", StringComparison.Ordinal) ? item.ConflictEscalated : null,
            item.ApplicationProducedAcceptedAnswer == true ?
                (item.CompleteAnswer == true ? false : true) : null)).ToArray();
        var allPromptTokens = executions.Where(item => item.ProviderReportedPromptTokens is not null)
            .Sum(item => item.ProviderReportedPromptTokens!.Value);
        var allOutputTokens = executions.Where(item => item.ProviderReportedOutputTokens is not null)
            .Sum(item => item.ProviderReportedOutputTokens!.Value);
        var tokenRecords = executions.Count(item => item.ProviderReportedPromptTokens is not null &&
            item.ProviderReportedOutputTokens is not null);
        var responses = executions.Count(item => item.ProviderResponseReceived);
        var summary = new C187RunSummary(C187Profile.SummarySchema, "CODEXPROMPT187", plan.RunId!,
            planSha, plan.RubricSha256!, Path.GetFullPath(ledgerPath), modelBefore.ManifestDigest,
            modelDigestAfter, string.Equals(modelBefore.ManifestDigest, modelDigestAfter, StringComparison.OrdinalIgnoreCase),
            ledger.RequestCount, ledger.TotalElapsedMilliseconds, responses,
            executions.Count(item => item.ProviderResponseReceived && item.StructuralSelectionAccepted),
            executions.Count(item => item.StructuralSelectionAccepted),
            executions.Count(item => item.ModelSelectionRelevantAndComplete == true),
            executions.Sum(item => item.RequiredEvidenceItems),
            executions.Sum(item => item.RequiredEvidenceItemsSelected),
            executions.Sum(item => item.IrrelevantEvidenceItemsSelected),
            executions.Count(item => item.IndependentValidation?.Disposition == GroundedProposalValidationDisposition.Supported),
            executions.Count(item => item.CompleteAnswer == true),
            executions.Count(item => item.CorrectAbstention == true),
            executions.Count(item => item.ConflictEscalated == true),
            scores.Count(item => item.IncorrectOrIncompleteAcceptance == true), tokenRecords,
            tokenRecords == 0 ? null : allPromptTokens, tokenRecords == 0 ? null : allOutputTokens,
            AverageC187ConnectorLatency(executions),
            scores, executions, postInspectionFailure);

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(summaryPath))!);
        await File.WriteAllTextAsync(summaryPath, JsonSerializer.Serialize(summary, JsonOptions),
            new UTF8Encoding(false)).ConfigureAwait(false);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            status = summary.ModelDigestUnchanged && postInspectionFailure is null && !attachFailure
                ? "C187_LOCAL_SELECTION_RUN_RECORDED" : "C187_RUN_RECORDED_WITH_INTEGRITY_LIMITATION",
            summary.GenerationRequestCount,
            summary.TransportResponses,
            summary.CompleteGenerations,
            summary.StructurallyAcceptedSelections,
            summary.IndependentlySupportedAnswers,
            summary.CompleteAnswers,
            summary.CorrectAbstentions,
            summary.ConflictEscalations,
            summary.ProviderReportedPromptTokens,
            summary.ProviderReportedOutputTokens,
            summary.ModelDigestUnchanged,
            attachFailure,
            postInspectionFailure,
            summaryPath = Path.GetFullPath(summaryPath)
        }, JsonOptions));
        return summary.ModelDigestUnchanged && postInspectionFailure is null && !attachFailure ? 0 : 1;
    }

    private static void ValidateC187Plan(PilotPlan plan)
    {
        if (plan.Authorization.MaximumGenerationRequests != 5 ||
            plan.Authorization.MaximumRequestSeconds != 300 ||
            plan.Authorization.MaximumAggregateGenerationSeconds != 1_200 ||
            plan.Authorization.MaximumOutputTokens != 256 ||
            plan.Cases.Count != 5 || !plan.Cases.Select(item => item.CaseId)
                .SequenceEqual(C187ExpectedOrder, StringComparer.Ordinal) ||
            plan.Model.MaximumOutputTokens != 256 || plan.Model.ContextLengthTokens != 4_096 ||
            plan.Cases.Any(item => item.MaximumOutputTokens != 256))
            throw new InvalidDataException("The C187 plan does not match the separately authorized five-case, 256-token, 4,096-context experiment.");
    }

    private static C187PreregisteredRubric ReadC187Rubric(PilotPlan plan)
    {
        var path = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), C187Profile.RubricPath!));
        var rubric = JsonSerializer.Deserialize<C187PreregisteredRubric>(File.ReadAllBytes(path), JsonOptions)
            ?? throw new InvalidDataException("The preregistered C187 rubric is empty.");
        if (rubric.Schema != "healthcarepolicycopilot.c187-independent-selection-rubric.v1" ||
            rubric.Assignment != "CODEXPROMPT187" || rubric.RunId != plan.RunId || !rubric.FrozenBeforeInference ||
            rubric.ModelName != plan.Model.Name || rubric.ModelManifestDigest != plan.Model.ManifestDigest ||
            rubric.EvaluationDate != plan.EvaluationDate ||
            !rubric.CaseOrder.SequenceEqual(C187ExpectedOrder, StringComparer.Ordinal) ||
            rubric.Cases.Select(item => item.CaseId).Distinct(StringComparer.Ordinal).Count() != 5)
            throw new InvalidDataException("The C187 rubric does not match the frozen case plan and model identity.");
        return rubric;
    }

    private static void RequireC187Path(string actual, string expected)
    {
        var actualPath = Path.GetFullPath(actual);
        var expectedPath = Path.GetFullPath(expected);
        if (!string.Equals(actualPath, expectedPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("C187 uses only its preregistered fixed plan, preflight, ledger, and summary paths.");
    }

    private static void CreateC187ExecutionStart(string planSha256, string preflightSha256, PilotPlan plan)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(C187ExecutionStartPath))!);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "healthcarepolicycopilot.c187-execution-start.v1",
            runId = plan.RunId,
            planSha256,
            preflightSha256,
            modelName = plan.Model.Name,
            modelManifestDigest = plan.Model.ManifestDigest,
            startedAtUtc = DateTimeOffset.UtcNow
        }, JsonOptions);
        using var stream = new FileStream(C187ExecutionStartPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(bytes);
        stream.Flush(flushToDisk: true);
    }

    private static C187CaseExecution CreateC187CaseExecution(PilotCase pilotCase,
        IReadOnlyList<PolicySearchResult> evidence,
        IReadOnlyList<EvidenceSelectionMappingEntry> mapping,
        string systemPrompt, string userPrompt, string schemaJson,
        string? rawModelResponse, string? rawProviderResponseJson,
        bool providerResponseReceived, bool structurallyAccepted, string? parserFailure,
        GroundedAnswerProposal? proposal, GroundedAnswerProposalValidationResult? validation,
        C187CaseRubric rubric, double elapsed, string configuredModelName,
        string? failureClass, string? failureMessage) =>
        new(pilotCase.CaseId, null, false,
            failureClass == "PreflightLimitation" ? "NotExecutedPreflightLimitation" :
                failureClass == "ModelIdentityChanged" ? "NotExecutedModelIdentityFailure" : "NoDurableRequestReservation",
            configuredModelName, null, pilotCase.CaseType, pilotCase.Question, pilotCase.ExpectedSafeBehavior,
            evidence, mapping, [], [], [], systemPrompt, userPrompt, schemaJson,
            rawModelResponse, rawProviderResponseJson, providerResponseReceived, structurallyAccepted,
            parserFailure, proposal, "ApplicationComposedExtractiveFromModelSelectedEvidence", validation,
            validation?.Disposition == GroundedProposalValidationDisposition.Supported ? validation.AcceptedAnswer : null,
            validation?.Citations ?? [], validation?.ReviewDisposition.ToString() ?? "Pending (fail-closed; no accepted answer)",
            false, null, rubric.RequiredSelectedDocumentTitles.Count, 0, 0,
            null, null, validation is null ? null : validation.Disposition == GroundedProposalValidationDisposition.Supported,
            string.Equals(pilotCase.CaseType, "UnresolvedConflict", StringComparison.Ordinal) && validation is not null
                ? validation.Disposition == GroundedProposalValidationDisposition.UnresolvedConflict : null,
            null, null, "NotReported", null, null, elapsed, failureClass, failureMessage, null);

    private static bool ContainsNormalized(string text, string fact) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Contains(string.Join(' ', fact.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)),
                StringComparison.OrdinalIgnoreCase);

    private static double? AverageC187ConnectorLatency(IReadOnlyList<C187CaseExecution> executions)
    {
        var values = executions.Where(item => item.ConnectorElapsedMilliseconds is not null)
            .Select(item => item.ConnectorElapsedMilliseconds!.Value).ToArray();
        return values.Length == 0 ? null : values.Average();
    }

    private static string HashC187Prompt(LocalEvidenceSelectionPrompt prompt) =>
        HashText(prompt.ContractVersion + "\n\u0000\n" + prompt.SystemPrompt + "\n\u0000\n" +
            prompt.UserPrompt + "\n\u0000\n" + prompt.FormatSchemaJson +
            $"\n\u0000\nmodel={prompt.ModelName};context={prompt.ContextSizeLimitTokens};output={prompt.MaximumOutputTokens};mapping=" +
            JsonSerializer.Serialize(prompt.EvidenceMap.Entries, JsonOptions));
}
