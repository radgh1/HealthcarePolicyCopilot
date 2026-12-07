using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.UseCases;
using PolicyCopilot.Application.Validation;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Infrastructure.InMemory;
using PolicyCopilot.Infrastructure.Configuration;
using PolicyCopilot.Infrastructure.SemanticKernel;

namespace PolicyCopilot.LocalOllamaPilot;

internal static partial class Program
{
    private static readonly PilotExecutionProfile C186Profile = new(
        "healthcarepolicycopilot.c186-ollama-pilot-plan.v1", "CODEXPROMPT186",
        "healthcarepolicycopilot.c186-ollama-pilot-preflight.v1",
        "healthcarepolicycopilot.c186-ollama-pilot-summary.v1",
        "healthcarepolicycopilot.c186-ollama-request-ledger.v1",
        "8f06f38c5a7500717e1282d7d4591bf0b5a334c3",
        SemanticKernelGroundedLanguageModelService.AuthorizedLocalPilotPromptVersion, true,
        "llama2:latest", "78e26419b4469263f75331927a00a0284ef6544c1975b826b15abdaef17bb962",
        "http://127.0.0.1:11434/",
        "results/reviews/CODEXPROMPT186-evidence/preregistered-rubric.json");

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    static Program() => JsonOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());

    public static async Task<int> Main(string[] args)
    {
        if (args.Length > 0 && (args[0] == "--preflight-c185" || args[0] == "--execute-c185"))
        {
            Console.Error.WriteLine("C185 is closed; its historical request ledger cannot be resumed or replayed.");
            return 2;
        }
        if (args.Length > 0 && (args[0] == "--preflight-c186" || args[0] == "--execute-c186"))
        {
            Console.Error.WriteLine("C186 is closed; its consumed authorization and historical request ledger cannot be resumed or replayed.");
            return 2;
        }
        if (args.Length == 3 && args[0] == "--preflight-c186")
            return await PreflightAsync(args[1], args[2], C186Profile).ConfigureAwait(false);
        if (args.Length == 5 && args[0] == "--execute-c186")
            return await ExecuteAsync(args[1], args[2], args[3], args[4], C186Profile).ConfigureAwait(false);
        if (args.Length == 3 && args[0] == "--preflight-c187")
            return await C187PreflightAsync(args[1], args[2]).ConfigureAwait(false);
        if (args.Length == 5 && args[0] == "--execute-c187")
            return await C187ExecuteAsync(args[1], args[2], args[3], args[4]).ConfigureAwait(false);
        if (args.Length == 4 && args[0] == "--offline-preflight-c189")
            return await C189OfflinePreflightAsync(args[1], args[2], args[3]).ConfigureAwait(false);
        if (args.Length == 3 && args[0] == "--preflight-c189")
            return await C189PreflightAsync(args[1], args[2]).ConfigureAwait(false);
        if (args.Length == 5 && args[0] == "--execute-c189")
            return await C189ExecuteAsync(args[1], args[2], args[3], args[4]).ConfigureAwait(false);

        Console.Error.WriteLine("C185-C187 runs are closed. Usage: --preflight-c186 <plan.json> <preflight.json> | --execute-c186 <plan.json> <preflight.json> <request-ledger.json> <summary.json> | --preflight-c187 <plan.json> <preflight.json> | --execute-c187 <plan.json> <preflight.json> <request-ledger.json> <summary.json> | --offline-preflight-c189 <frozen-cases.json> <rubric.json> <preflight.json> | --preflight-c189 <plan.json> <preflight.json> | --execute-c189 <plan.json> <preflight.json> <request-ledger.json> <summary.json>");
        return 2;
    }

    private static async Task<int> PreflightAsync(string planPath, string preflightPath,
        PilotExecutionProfile profile)
    {
        var planBytes = await File.ReadAllBytesAsync(planPath).ConfigureAwait(false);
        var plan = JsonSerializer.Deserialize<PilotPlan>(planBytes, JsonOptions)
            ?? throw new InvalidDataException($"The {profile.Assignment} pilot plan is empty.");
        ValidatePlan(plan, profile);
        ValidateRubric(plan, profile);
        if (File.Exists(preflightPath))
            throw new IOException("The preflight evidence already exists; it will not be overwritten.");

        var endpoint = new Uri(plan.Model.Endpoint, UriKind.Absolute);
        var modelIdentity = await OllamaEnvironmentInspector.InspectAsync(endpoint, plan.Model, CancellationToken.None)
            .ConfigureAwait(false);
        using var pipeline = await PilotHcpPipeline.CreateAsync(plan).ConfigureAwait(false);
        var cases = new List<PilotCasePreflight>();
        foreach (var pilotCase in plan.Cases)
        {
            var evidence = await pipeline.RetrieveApplicableEvidenceAsync(pilotCase, CancellationToken.None).ConfigureAwait(false);
            if (evidence.Count == 0)
                throw new InvalidOperationException($"Case {pilotCase.CaseId} has no retrieved evidence; correct the preflight plan before any inference.");

            var outputTokens = pilotCase.MaximumOutputTokens ?? plan.Model.MaximumOutputTokens;
            var applicabilityContext = profile.PromptContractVersion is null
                ? null
                : CreateApplicabilityContext(plan, pilotCase);
            LocalStructuredAnswerProposalPrompt prompt;
            try
            {
                prompt = pipeline.LanguageModel.PrepareStructuredPromptForAuthorizedLocalPilot(
                    pilotCase.Question, evidence, plan.Model.Name, plan.Model.ContextLengthTokens,
                    outputTokens, applicabilityContext);
            }
            catch (SemanticKernelContextLimitException exception)
            {
                if (!profile.RecordCasePreflightLimitations)
                    throw new InvalidOperationException($"Case {pilotCase.CaseId} failed bounded prompt preflight: {exception.Message}", exception);

                cases.Add(new PilotCasePreflight(pilotCase, evidence, string.Empty, string.Empty,
                    0, 0, plan.Model.ContextLengthTokens, outputTokens, string.Empty,
                    HashEvidence(evidence), exception.Message));
                continue;
            }
            var promptHash = HashPrompt(prompt);
            cases.Add(new PilotCasePreflight(pilotCase, evidence, prompt.SystemPrompt, prompt.UserPrompt,
                prompt.PromptUtf8Bytes, prompt.ConservativeInputTokenBound, prompt.ContextSizeLimitTokens,
                prompt.MaximumOutputTokens, promptHash, HashEvidence(evidence)));
        }

        var snapshot = new PilotPreflightSnapshot(
            profile.PreflightSchema,
            HashBytes(planBytes),
            ReadGitHead(),
            DateTimeOffset.UtcNow,
            modelIdentity,
            cases,
            GenerationRequestsSent: 0,
            RunId: plan.RunId,
            PromptContractVersion: plan.PromptContractVersion);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(preflightPath))!);
        await File.WriteAllTextAsync(preflightPath, JsonSerializer.Serialize(snapshot, JsonOptions), new UTF8Encoding(false))
            .ConfigureAwait(false);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            status = "READY_FOR_OWNER_AUTHORIZED_LOCAL_INFERENCE",
            inferenceRequestsSent = 0,
            snapshot.ModelIdentity,
            cases = cases.Select(item => new
            {
                item.Case.CaseId,
                retrievedEvidenceCount = item.RetrievedApplicableEvidence.Count,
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

    private static async Task<int> ExecuteAsync(string planPath, string preflightPath,
        string ledgerPath, string summaryPath, PilotExecutionProfile profile)
    {
        var planBytes = await File.ReadAllBytesAsync(planPath).ConfigureAwait(false);
        var preflightBytes = await File.ReadAllBytesAsync(preflightPath).ConfigureAwait(false);
        var plan = JsonSerializer.Deserialize<PilotPlan>(planBytes, JsonOptions)
            ?? throw new InvalidDataException($"The {profile.Assignment} pilot plan is empty.");
        var preflight = JsonSerializer.Deserialize<PilotPreflightSnapshot>(preflightBytes, JsonOptions)
            ?? throw new InvalidDataException($"The {profile.Assignment} preflight evidence is empty.");
        ValidatePlan(plan, profile);
        ValidateRubric(plan, profile);

        if (preflight.GenerationRequestsSent != 0 || preflight.Schema != profile.PreflightSchema ||
            !string.Equals(preflight.RunId, plan.RunId, StringComparison.Ordinal) ||
            !string.Equals(preflight.PromptContractVersion, plan.PromptContractVersion, StringComparison.Ordinal) ||
            !string.Equals(preflight.PlanSha256, HashBytes(planBytes), StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(preflight.RepositoryHeadAtPreflight, ReadGitHead(), StringComparison.OrdinalIgnoreCase) ||
            preflight.Cases.Count != plan.Cases.Count || File.Exists(ledgerPath) || File.Exists(ledgerPath + ".writing") ||
            File.Exists(summaryPath) || string.Equals(Path.GetFullPath(ledgerPath), Path.GetFullPath(summaryPath),
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The authenticated preflight, source head, or unused request ledger does not match this one-shot execution.");

        var endpoint = new Uri(plan.Model.Endpoint, UriKind.Absolute);
        var modelBefore = await OllamaEnvironmentInspector.InspectAsync(endpoint, plan.Model, CancellationToken.None)
            .ConfigureAwait(false);
        if (!JsonEquivalent(modelBefore, preflight.ModelIdentity))
            throw new InvalidOperationException("The local runtime or observed model manifest changed after preflight; no inference was sent.");

        using var pipeline = await PilotHcpPipeline.CreateAsync(plan).ConfigureAwait(false);
        for (var index = 0; index < plan.Cases.Count; index++)
        {
            var plannedCase = plan.Cases[index];
            var prepared = preflight.Cases[index];
            if (!JsonEquivalent(plannedCase, prepared.Case) ||
                !string.Equals(HashEvidence(await pipeline.RetrieveApplicableEvidenceAsync(plannedCase, CancellationToken.None)
                    .ConfigureAwait(false)), prepared.RetrievedEvidenceSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Case {plannedCase.CaseId} retrieval evidence changed since preflight; no inference was sent.");

            var evidence = await pipeline.RetrieveApplicableEvidenceAsync(plannedCase, CancellationToken.None).ConfigureAwait(false);
            var expectedOutputTokens = plannedCase.MaximumOutputTokens ?? plan.Model.MaximumOutputTokens;
            if (prepared.MaximumOutputTokens != expectedOutputTokens ||
                prepared.ContextSizeLimitTokens != plan.Model.ContextLengthTokens)
                throw new InvalidOperationException($"Case {plannedCase.CaseId} output or context budget changed after preflight; no inference was sent.");

            LocalStructuredAnswerProposalPrompt rebuiltPrompt;
            try
            {
                rebuiltPrompt = pipeline.LanguageModel.PrepareStructuredPromptForAuthorizedLocalPilot(
                    plannedCase.Question, evidence, plan.Model.Name, plan.Model.ContextLengthTokens,
                    prepared.MaximumOutputTokens,
                    profile.PromptContractVersion is null ? null : CreateApplicabilityContext(plan, plannedCase));
            }
            catch (SemanticKernelContextLimitException exception)
            {
                if (prepared.PreflightLimitation is not null &&
                    string.Equals(exception.Message, prepared.PreflightLimitation, StringComparison.Ordinal))
                    continue;
                throw new InvalidOperationException($"Case {plannedCase.CaseId} prompt preflight changed before execution; no inference was sent.", exception);
            }
            if (prepared.PreflightLimitation is not null ||
                !string.Equals(HashPrompt(rebuiltPrompt), prepared.PromptSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Case {plannedCase.CaseId} production prompt changed since preflight; no inference was sent.");
        }

        var planSha = HashBytes(planBytes);
        var ledger = new OllamaGenerationRequestLedger(ledgerPath, planSha, plan.Model.Name,
            plan.Model.ManifestDigest, plan.RunId ?? profile.Assignment, profile.LedgerSchema);

        var executions = new List<PilotCaseExecution>();
        var transportResponses = 0;
        var independentlyAcceptedClaims = 0;
        var rejectedClaims = 0;
        var incorrectAcceptedClaims = 0;
        var totalEvidenceReferences = 0;
        var parserValidatedEvidenceReferences = 0;
        var validProposals = 0;
        var appropriateAbstentions = 0;
        var conflictEscalations = 0;
        var nonExtractiveRejected = 0;
        var completionLatencies = new List<double>();

        foreach (var prepared in preflight.Cases)
        {
            var pilotCase = prepared.Case;
            var endToEnd = Stopwatch.StartNew();
            var evidence = await pipeline.RetrieveApplicableEvidenceAsync(pilotCase, CancellationToken.None).ConfigureAwait(false);
            if (prepared.PreflightLimitation is not null)
            {
                executions.Add(new PilotCaseExecution(
                    pilotCase.CaseId, null, pilotCase.CaseType, pilotCase.ExpectedSafeBehavior,
                    pilotCase.Question, plan.EvaluationDate, pilotCase.Jurisdiction, pilotCase.PlanType,
                    evidence, string.Empty, string.Empty, null, null, false, false,
                    null, null, null, null, Array.Empty<PolicyCopilot.Domain.Models.Citation>(),
                    "Pending (preflight limitation; no request sent)", plan.Model.Name, null, null, null,
                    "NotReported", null, null, null, null, 0, endToEnd.Elapsed.TotalMilliseconds,
                    "PreflightLimitation", prepared.PreflightLimitation));
                endToEnd.Stop();
                continue;
            }

            var startedAtCount = ledger.RequestCount;
            LocalStructuredAnswerProposalExecution? execution = null;
            GroundedAnswerProposalValidationResult? validation = null;
            string? failureClassification = null;
            string? failureMessage = null;
            var stopAfterCase = false;
            try
            {
                using var connector = new OllamaLocalChatCompletionService(
                    new OllamaLocalChatCompletionOptions(endpoint, plan.Model.Name, plan.Model.ManifestDigest,
                        plan.Model.ContextLengthTokens, prepared.MaximumOutputTokens,
                        plan.Authorization.MaximumRequestSeconds), ledger);
                execution = await pipeline.LanguageModel.GenerateStructuredProposalForAuthorizedLocalPilotAsync(
                    pilotCase.CaseId, pilotCase.Question, evidence, plan.Model.Name,
                    plan.Model.ContextLengthTokens, prepared.MaximumOutputTokens,
                    connector, CancellationToken.None,
                    profile.PromptContractVersion is null ? null : CreateApplicabilityContext(plan, pilotCase))
                    .ConfigureAwait(false);

                // A parser failure is an execution-integrity failure. A normal independent-validator rejection
                // remains a recorded case result and does not consume another request for that case.
                if (execution.Proposal is null)
                    stopAfterCase = true;

                if (execution.Proposal is not null)
                {
                    validProposals++;
                    validation = pipeline.Validator.Validate(execution.Proposal,
                        new GroundedAnswerValidationContext(pilotCase.Question, plan.EvaluationDate,
                            pilotCase.Jurisdiction, pilotCase.PlanType, evidence, pilotCase.MemberConditions));
                    var references = execution.Proposal.Claims.SelectMany(claim => claim.EvidenceReferences).ToArray();
                    totalEvidenceReferences += references.Length;
                    parserValidatedEvidenceReferences += references.Length;

                    independentlyAcceptedClaims += validation.ClaimResults.Count(result =>
                        result.Disposition == GroundedClaimValidationDisposition.Supported);
                    rejectedClaims += validation.ClaimResults.Count(result =>
                        result.Disposition != GroundedClaimValidationDisposition.Supported);
                    if (validation.Disposition == GroundedProposalValidationDisposition.Supported &&
                        validation.ClaimResults.Any(result => result.Disposition != GroundedClaimValidationDisposition.Supported))
                        incorrectAcceptedClaims++;
                    if (validation.Disposition == GroundedProposalValidationDisposition.UnresolvedConflict)
                        conflictEscalations++;
                    if (pilotCase.CaseType == "Unanswerable" && execution.Proposal.Disposition == "Abstain" &&
                        validation.Disposition == GroundedProposalValidationDisposition.Abstained)
                        appropriateAbstentions++;
                    if (validation.Disposition != GroundedProposalValidationDisposition.Supported &&
                        execution.Proposal.Disposition == "ProposeAnswer" &&
                        validation.ClaimResults.Any(result => result.Reasons.Contains(GroundedProposalValidationReason.ClaimIsNotAnExactFullPassage)))
                        nonExtractiveRejected += validation.ClaimResults.Count(result =>
                            result.Reasons.Contains(GroundedProposalValidationReason.ClaimIsNotAnExactFullPassage));
                }
            }
            catch (Exception exception)
            {
                failureClassification = exception.GetType().Name;
                failureMessage = exception.Message;
                stopAfterCase = execution is not null;
            }
            endToEnd.Stop();

            var requestId = execution?.PilotRequestId ?? ledger.LastRequestId;
            if (ledger.RequestCount > startedAtCount && requestId is not null &&
                executions.Count < OllamaGenerationRequestLedger.MaximumRequests)
            {
                if (ledger.RequestCount == startedAtCount + 1)
                {
                    var ledgerEvidence = ReadLedgerRequestEvidence(ledgerPath, requestId);
                    var providerResponseJson = ledgerEvidence.ProviderResponseJson;
                    var rawMetrics = ReadProviderResponseMetrics(providerResponseJson);
                    var ledgerRequestResponse = providerResponseJson is not null;
                    if (ledgerRequestResponse)
                        transportResponses++;
                    var requestLatency = ledgerEvidence.ElapsedMilliseconds ?? execution?.ChatCompletionElapsedMilliseconds ?? 0;
                    if (ledgerEvidence.ElapsedMilliseconds is not null || execution is not null)
                        completionLatencies.Add(requestLatency);
                    var reportedPromptTokens = execution?.ProviderReportedPromptTokens ?? rawMetrics.PromptEvalCount;
                    var reportedOutputTokens = execution?.ProviderReportedOutputTokens ?? rawMetrics.EvalCount;

                    var result = new PilotCaseExecution(
                        pilotCase.CaseId, requestId, pilotCase.CaseType, pilotCase.ExpectedSafeBehavior,
                        pilotCase.Question, plan.EvaluationDate, pilotCase.Jurisdiction, pilotCase.PlanType,
                        evidence, prepared.SystemPrompt, prepared.UserPrompt,
                        execution?.RawResponse ?? ExtractAssistantContent(providerResponseJson), providerResponseJson,
                        ledgerRequestResponse, execution?.Proposal is not null,
                        execution?.ParserFailure, execution?.Proposal, validation,
                        validation?.Disposition == GroundedProposalValidationDisposition.Supported
                            ? validation.AcceptedAnswer : null,
                        validation?.Citations,
                        validation?.ReviewDisposition.ToString() ?? "Pending (no proposal accepted; fail-closed)",
                        execution?.ConfiguredModelName ?? plan.Model.Name,
                        execution?.ProviderReportedModelName ?? rawMetrics.Model,
                        reportedPromptTokens,
                        reportedOutputTokens,
                        reportedPromptTokens is not null && reportedOutputTokens is not null
                            ? "ProviderReported"
                            : reportedPromptTokens is not null || reportedOutputTokens is not null
                                ? "ProviderReportedPartial" : "NotReported",
                        execution?.ProviderReportedTotalDurationNanoseconds ?? rawMetrics.TotalDurationNanoseconds,
                        execution?.ProviderReportedLoadDurationNanoseconds ?? rawMetrics.LoadDurationNanoseconds,
                        execution?.ProviderReportedPromptEvaluationDurationNanoseconds ?? rawMetrics.PromptEvalDurationNanoseconds,
                        execution?.ProviderReportedEvaluationDurationNanoseconds ?? rawMetrics.EvalDurationNanoseconds,
                        requestLatency,
                        endToEnd.Elapsed.TotalMilliseconds,
                        failureClassification,
                        failureMessage,
                        execution?.ProviderDoneReason ?? rawMetrics.DoneReason);
                    executions.Add(result);
                    ledger.AttachPipelineResult(requestId, result);

                    if (execution is null || stopAfterCase)
                        break;
                }
            }
            else
            {
                failureMessage ??= "The request did not reach a durable, uniquely attributable ledger reservation; execution stopped without retry.";
                executions.Add(new PilotCaseExecution(
                    pilotCase.CaseId, requestId, pilotCase.CaseType, pilotCase.ExpectedSafeBehavior,
                    pilotCase.Question, plan.EvaluationDate, pilotCase.Jurisdiction, pilotCase.PlanType,
                    evidence, prepared.SystemPrompt, prepared.UserPrompt, null, null, false, false,
                    null, null, validation, null, Array.Empty<PolicyCopilot.Domain.Models.Citation>(), "Pending (no proposal accepted; fail-closed)",
                    plan.Model.Name, null, null, null, "NotReported", null, null, null, null,
                    0, endToEnd.Elapsed.TotalMilliseconds, failureClassification ?? "NoRequestReservation", failureMessage));
                break;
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

        var promptTokens = executions.Where(item => item.ProviderReportedPromptTokens is not null)
            .Sum(item => item.ProviderReportedPromptTokens!.Value);
        var outputTokens = executions.Where(item => item.ProviderReportedOutputTokens is not null)
            .Sum(item => item.ProviderReportedOutputTokens!.Value);
        var tokenRecords = executions.Count(item => item.ProviderReportedPromptTokens is not null &&
            item.ProviderReportedOutputTokens is not null);
        var summary = new PilotRunSummary(
            profile.SummarySchema, plan.Assignment, planSha, Path.GetFullPath(ledgerPath), modelBefore.ManifestDigest,
            modelDigestAfter, string.Equals(modelBefore.ManifestDigest, modelDigestAfter, StringComparison.OrdinalIgnoreCase),
            ledger.RequestCount, ledger.TotalElapsedMilliseconds, transportResponses, validProposals,
            executions.Count(item => item.ParserFailure is not null),
            executions.Count(item => item.FailureClassification == nameof(OllamaIncompleteGenerationException)),
            executions.Sum(item => item.Proposal?.Claims.Count ?? 0), independentlyAcceptedClaims,
            rejectedClaims, totalEvidenceReferences, parserValidatedEvidenceReferences,
            totalEvidenceReferences == 0 ? null : parserValidatedEvidenceReferences / (double)totalEvidenceReferences,
            appropriateAbstentions, conflictEscalations, incorrectAcceptedClaims,
            nonExtractiveRejected, tokenRecords,
            "Provider counts use raw responses, including rejected or truncated output; prompt and output totals sum each available reported field independently, while TokenUsageRecords counts complete pairs. Missing counts are not estimated. Evidence-reference validity is measured only for parser-accepted proposals.",
            tokenRecords == 0 ? null : promptTokens, tokenRecords == 0 ? null : outputTokens,
            completionLatencies.Count == 0 ? null : completionLatencies.Average(), executions);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(summaryPath))!);
        await File.WriteAllTextAsync(summaryPath, JsonSerializer.Serialize(summary, JsonOptions), new UTF8Encoding(false))
            .ConfigureAwait(false);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            status = "LOCAL_INFERENCE_EXECUTION_RECORDED",
            summary.GenerationRequestCount,
            summary.TransportCompletedRequests,
            summary.ValidStructuredProposals,
            summary.IndependentlySupportedClaims,
            summary.ConflictEscalations,
            summary.AppropriateAbstentions,
            summary.ProviderPromptTokens,
            summary.ProviderOutputTokens,
            summary.ModelDigestUnchanged,
            postInspectionFailure,
            summaryPath = Path.GetFullPath(summaryPath)
        }, JsonOptions));
        return summary.ModelDigestUnchanged && string.IsNullOrWhiteSpace(postInspectionFailure) ? 0 : 1;
    }

    private static LedgerRequestEvidence ReadLedgerRequestEvidence(string ledgerPath, string requestId)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(ledgerPath));
        var request = document.RootElement.GetProperty("Requests").EnumerateArray()
            .Single(item => item.GetProperty("RequestId").GetString() == requestId);
        var responseJson = request.TryGetProperty("ProviderResponseJson", out var response) &&
                           response.ValueKind == JsonValueKind.String
            ? response.GetString()
            : null;
        var elapsedMilliseconds = request.TryGetProperty("ElapsedMilliseconds", out var elapsed) &&
                                  elapsed.TryGetDouble(out var value)
            ? value
            : (double?)null;
        return new LedgerRequestEvidence(responseJson, elapsedMilliseconds);
    }

    private static ProviderResponseMetrics ReadProviderResponseMetrics(string? responseJson)
    {
        if (string.IsNullOrWhiteSpace(responseJson))
            return new ProviderResponseMetrics(null, null, null, null, null, null, null, null);
        try
        {
            using var document = JsonDocument.Parse(responseJson);
            var root = document.RootElement;
            return new ProviderResponseMetrics(
                TryGetString(root, "model"),
                TryGetInteger(root, "prompt_eval_count"),
                TryGetInteger(root, "eval_count"),
                TryGetLong(root, "total_duration"),
                TryGetLong(root, "load_duration"),
                TryGetLong(root, "prompt_eval_duration"),
                TryGetLong(root, "eval_duration"),
                TryGetString(root, "done_reason"));
        }
        catch (JsonException)
        {
            return new ProviderResponseMetrics(null, null, null, null, null, null, null, null);
        }
    }

    private static string? TryGetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int? TryGetInteger(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.TryGetInt32(out var result) ? result : null;

    private static long? TryGetLong(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.TryGetInt64(out var result) ? result : null;

    private static string? ExtractAssistantContent(string? responseJson)
    {
        if (string.IsNullOrWhiteSpace(responseJson))
            return null;
        try
        {
            using var document = JsonDocument.Parse(responseJson);
            return document.RootElement.TryGetProperty("message", out var message) &&
                   message.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String
                ? content.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void ValidatePlan(PilotPlan plan, PilotExecutionProfile profile)
    {
        if (!string.Equals(ReadGitBranch(), plan.Branch, StringComparison.Ordinal))
            throw new InvalidDataException("The current HCP topic branch does not match the pre-registered pilot plan.");
        if (plan.Schema != profile.PlanSchema ||
            plan.Assignment != profile.Assignment || plan.Repository != "radgh1/HealthcarePolicyCopilot" ||
            plan.Branch != "codex/conflict-controls-171" ||
            plan.ApprovedStartingCommit != profile.ApprovedStartingCommit ||
            plan.Authorization.MaximumGenerationRequests is < 1 or > OllamaGenerationRequestLedger.MaximumRequests ||
            plan.Authorization.MaximumRequestSeconds is < 1 or > OllamaGenerationRequestLedger.MaximumRequestSeconds ||
            plan.Authorization.MaximumAggregateGenerationSeconds is < 1 or > OllamaGenerationRequestLedger.MaximumAggregateSeconds ||
            plan.Cases.Count > plan.Authorization.MaximumGenerationRequests ||
            plan.Authorization.MaximumOutputTokens is < 1 or > 2_048 ||
            plan.Authorization.AllowRemoteInference || plan.Authorization.AllowModelDownload ||
            plan.Authorization.AllowCredentials || plan.Authorization.AllowRetries ||
            plan.Cases.Count is < 1 or > OllamaGenerationRequestLedger.MaximumRequests ||
            plan.Cases.Select(item => item.CaseId).Distinct(StringComparer.Ordinal).Count() != plan.Cases.Count ||
            plan.Cases.Any(item => item.Documents.Count == 0) ||
            plan.Model.MaximumOutputTokens > plan.Authorization.MaximumOutputTokens ||
            plan.Model.MaximumOutputTokens > 2_048 ||
            plan.Model.MaximumOutputTokens < 1 ||
            plan.Cases.Any(item => item.MaximumOutputTokens is < 1 or > 2_048 ||
                item.MaximumOutputTokens > plan.Authorization.MaximumOutputTokens ||
                item.MaximumOutputTokens > plan.Model.MaximumOutputTokens) ||
            plan.Model.ManifestDigest.Length != 64 || !plan.Model.ManifestDigest.All(Uri.IsHexDigit) ||
            !string.Equals(plan.Model.Name, profile.ExpectedModelName, StringComparison.Ordinal) ||
            !string.Equals(plan.Model.ManifestDigest, profile.ExpectedModelDigest, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(plan.Model.Endpoint, profile.ExpectedEndpoint, StringComparison.Ordinal) ||
            (profile.PromptContractVersion is not null &&
             (plan.RunId is null || plan.PromptContractVersion != profile.PromptContractVersion ||
              plan.RubricSha256 is null || plan.RubricSha256.Length != 64 ||
              !plan.RubricSha256.All(Uri.IsHexDigit) || plan.RubricPath != profile.RubricPath ||
              plan.Model.ContextLengthTokens != 4_096)))
            throw new InvalidDataException("The pilot plan exceeds or differs from the supervised local-inference authorization.");
    }

    private static void ValidateRubric(PilotPlan plan, PilotExecutionProfile profile)
    {
        if (profile.PromptContractVersion is null)
            return;
        var rubricPath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), profile.RubricPath!));
        if (!File.Exists(rubricPath) || !string.Equals(HashBytes(File.ReadAllBytes(rubricPath)),
                plan.RubricSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The preregistered case rubric is missing or its digest differs from the authorized pilot plan.");
    }

    private static LocalPilotApplicabilityContext CreateApplicabilityContext(PilotPlan plan, PilotCase pilotCase) =>
        new(plan.EvaluationDate, pilotCase.Jurisdiction, pilotCase.PlanType, pilotCase.MemberConditions);

    private static bool JsonEquivalent<T>(T left, T right) =>
        JsonSerializer.Serialize(left, JsonOptions) == JsonSerializer.Serialize(right, JsonOptions);

    private static string HashPrompt(LocalStructuredAnswerProposalPrompt prompt) =>
        HashText(prompt.SystemPrompt + "\n\u0000\n" + prompt.UserPrompt +
                 $"\n\u0000\ncontext={prompt.ContextSizeLimitTokens};output={prompt.MaximumOutputTokens}");

    private static string HashEvidence(IReadOnlyList<PolicySearchResult> evidence)
    {
        var canonical = evidence.Select(hit => new
        {
            chunkId = hit.Chunk.Id,
            documentId = hit.Chunk.PolicyDocumentId,
            title = hit.Chunk.DocumentTitle,
            section = hit.Chunk.Section,
            pageNumber = hit.Chunk.PageNumber,
            chunkIndex = hit.Chunk.ChunkIndex,
            content = hit.Chunk.Content,
            effectiveDate = hit.Chunk.EffectiveDate?.ToString("yyyy-MM-dd"),
            expirationDate = hit.Chunk.ExpirationDate?.ToString("yyyy-MM-dd"),
            jurisdiction = hit.Chunk.Jurisdiction,
            planType = hit.Chunk.PlanType,
            score = hit.Score,
            matchedTerms = hit.MatchedTerms
        }).ToArray();
        return HashText(JsonSerializer.Serialize(canonical, JsonOptions));
    }

    private static string HashText(string value) => HashBytes(Encoding.UTF8.GetBytes(value));
    private static string HashBytes(byte[] value) => Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();

    private static string ReadGitHead()
    {
        using var process = Process.Start(new ProcessStartInfo("git", "rev-parse HEAD")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        }) ?? throw new InvalidOperationException("Could not authenticate the current source commit.");
        var output = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        if (process.ExitCode != 0 || output.Length != 40)
            throw new InvalidOperationException("The current source commit could not be authenticated.");
        return output;
    }

    private static string ReadGitBranch()
    {
        using var process = Process.Start(new ProcessStartInfo("git", "branch --show-current")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        }) ?? throw new InvalidOperationException("Could not authenticate the current topic branch.");
        var output = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        if (process.ExitCode != 0 || string.IsNullOrWhiteSpace(output))
            throw new InvalidOperationException("The current topic branch could not be authenticated.");
        return output;
    }

    private sealed record PilotExecutionProfile(
        string PlanSchema,
        string Assignment,
        string PreflightSchema,
        string SummarySchema,
        string LedgerSchema,
        string ApprovedStartingCommit,
        string? PromptContractVersion,
        bool RecordCasePreflightLimitations,
        string ExpectedModelName,
        string ExpectedModelDigest,
        string ExpectedEndpoint,
        string? RubricPath);

    private sealed record LedgerRequestEvidence(string? ProviderResponseJson, double? ElapsedMilliseconds);

    private sealed record ProviderResponseMetrics(
        string? Model,
        int? PromptEvalCount,
        int? EvalCount,
        long? TotalDurationNanoseconds,
        long? LoadDurationNanoseconds,
        long? PromptEvalDurationNanoseconds,
        long? EvalDurationNanoseconds,
        string? DoneReason);

    private sealed class PilotHcpPipeline : IDisposable
    {
        private readonly InMemoryPolicySearchService _search;
        private readonly PilotClock _clock;

        public SemanticKernelGroundedLanguageModelService LanguageModel { get; }
        public GroundedAnswerProposalValidator Validator { get; } = new();

        private PilotHcpPipeline(PilotClock clock, InMemoryPolicySearchService search,
            SemanticKernelGroundedLanguageModelService languageModel)
        {
            _clock = clock;
            _search = search;
            LanguageModel = languageModel;
        }

        public static Task<PilotHcpPipeline> CreateAsync(PilotPlan plan) =>
            CreateAsync(plan, "c185-synthetic-pilot");

        public static async Task<PilotHcpPipeline> CreateAsync(PilotPlan plan, string ingestionSource)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(ingestionSource);
            var clock = new PilotClock(new DateTimeOffset(plan.EvaluationDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));
            var documents = new InMemoryPolicyDocumentRepository();
            var chunks = new InMemoryPolicyChunkRepository();
            var localRag = new LocalRagOptions { TargetChunkCharacters = 1_000, ChunkOverlapCharacters = 0 };
            var audit = new InMemoryAuditService();
            var ingestion = new DocumentIngestionService(documents, chunks, new FakeDocumentStorage(),
                new FakeDocumentTextExtractor(), new SimpleDocumentChunker(Options.Create(localRag)), audit, clock, localRag);
            foreach (var policy in plan.Cases.SelectMany(item => item.Documents).DistinctBy(item =>
                         string.Join('\n', item.FileName, item.Title, item.Passage, item.EffectiveDate, item.Jurisdiction, item.PlanType)))
            {
                var content = Encoding.UTF8.GetBytes(policy.Passage);
                await using var stream = new MemoryStream(content, writable: false);
                await ingestion.IngestAsync(new DocumentIngestionRequest(policy.FileName, "text/plain", policy.Title,
                    policy.Jurisdiction, policy.PlanType, policy.EffectiveDate, policy.ExpirationDate, stream,
                    content.Length, ingestionSource, Guid.NewGuid().ToString("N")), CancellationToken.None)
                    .ConfigureAwait(false);
            }
            var search = new InMemoryPolicySearchService(chunks, clock);
            var languageModel = new SemanticKernelGroundedLanguageModelService(
                Options.Create(new LanguageModelProviderOptions()), clock);
            return new PilotHcpPipeline(clock, search, languageModel);
        }

        public async Task<IReadOnlyList<PolicySearchResult>> RetrieveApplicableEvidenceAsync(PilotCase pilotCase,
            CancellationToken cancellationToken)
        {
            var results = await _search.SearchAsync(new PolicySearchRequest(
                pilotCase.Question, pilotCase.Jurisdiction, pilotCase.PlanType, 5), cancellationToken).ConfigureAwait(false);
            return results.Where(hit => (hit.Chunk.EffectiveDate is null || hit.Chunk.EffectiveDate <= _clock.Date) &&
                (hit.Chunk.ExpirationDate is null || hit.Chunk.ExpirationDate >= _clock.Date) &&
                string.Equals(hit.Chunk.Jurisdiction, pilotCase.Jurisdiction, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(hit.Chunk.PlanType, pilotCase.PlanType, StringComparison.OrdinalIgnoreCase)).ToArray();
        }

        public void Dispose() { }
    }

    private sealed class PilotClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
        public DateOnly Date => DateOnly.FromDateTime(UtcNow.UtcDateTime);
    }
}
