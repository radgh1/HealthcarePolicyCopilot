using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PolicyCopilot.Application.Models;
using PolicyCopilot.Application.Validation;
using PolicyCopilot.Domain.Enums;
using PolicyCopilot.Domain.Models;
using PolicyCopilot.Infrastructure.SemanticKernel;

namespace PolicyCopilot.LocalOllamaPilot;

internal static partial class Program
{
    private const string C189RunRoot = "results/reviews/CODEXPROMPT189-evidence";
    private const string C187SourcePlanPath = "results/reviews/CODEXPROMPT187-evidence/c187-pilot-plan.json";
    private const string C187SourceRubricPath = "results/reviews/CODEXPROMPT187-evidence/preregistered-rubric.json";
    private const string C189FrozenCasesPath = $"{C189RunRoot}/frozen-cases.json";
    private const string C189RubricPath = $"{C189RunRoot}/preregistered-rubric.json";
    private const string C189OfflinePreflightPath = $"{C189RunRoot}/offline-preflight-verified.json";
    private const string C189PlanPath = $"{C189RunRoot}/c189-pilot-plan.json";
    private const string C189PreflightPath = $"{C189RunRoot}/preflight.json";
    private const string C189LedgerPath = $"{C189RunRoot}/request-ledger.json";
    private const string C189SummaryPath = $"{C189RunRoot}/actual-pilot-summary.json";
    private const string C189ExecutionStartPath = $"{C189RunRoot}/execution-started.json";
    private const string C189RunId = "c189-qwen3-8b-evidence-selection-2026-12-04-a";
    private const string C189ModelName = "qwen3:8b-q4_K_M";
    private const string C189Endpoint = "http://127.0.0.1:11434/";
    private const string C189ExpectedStartingCommit = "09f5ce4605ece5302555f4424f3e39accc97dcf8";
    private const int C189RequestContextLimitTokens = 4_096;
    private const int C189MaximumOutputTokens = 256;
    private static readonly string[] C189ExpectedOrder =
    [
        "C187-D-Unresolved-Outpatient-MRI-Conflict",
        "C187-E-Unanswerable-Telescope-Equipment",
        "C187-A-Simple-Extraction",
        "C187-B-Complementary-Home-Infusion",
        "C187-C-Applicable-Home-Therapy-Rider"
    ];

    private static async Task<int> C189OfflinePreflightAsync(string frozenCasesPath, string rubricPath,
        string preflightPath)
    {
        RequireC189Path(frozenCasesPath, C189FrozenCasesPath);
        RequireC189Path(rubricPath, C189RubricPath);
        RequireC189Path(preflightPath, C189OfflinePreflightPath);
        if (File.Exists(preflightPath))
            throw new IOException("C189 offline preflight evidence already exists and will not be overwritten.");

        var casesBytes = await File.ReadAllBytesAsync(frozenCasesPath).ConfigureAwait(false);
        var rubricBytes = await File.ReadAllBytesAsync(rubricPath).ConfigureAwait(false);
        var frozenCases = JsonSerializer.Deserialize<C189FrozenCaseFile>(casesBytes, JsonOptions)
            ?? throw new InvalidDataException("The C189 frozen-case input is empty.");
        var rubric = JsonSerializer.Deserialize<C189PreregisteredRubric>(rubricBytes, JsonOptions)
            ?? throw new InvalidDataException("The C189 frozen rubric is empty.");
        ValidateC189FrozenInputs(frozenCases, rubric, casesBytes, rubricBytes);

        var plan = new PilotPlan("healthcarepolicycopilot.c189-offline-preflight-input.v1", "CODEXPROMPT189",
            "radgh1/HealthcarePolicyCopilot", "codex/conflict-controls-171", C189ExpectedStartingCommit,
            DateTimeOffset.UtcNow, frozenCases.EvaluationDate,
            new PilotAuthorization(5, 300, 1_200, C189MaximumOutputTokens, false, false, false, false),
            new PilotModel("not-inspected-offline", C189Endpoint, C189ModelName, new string('0', 64), 0,
                "gguf", "qwen3", "8B", "Q4_K_M", 40_960, ["completion"],
                C189MaximumOutputTokens, C189RequestContextLimitTokens),
            frozenCases.Cases, C189RunId, LocalPolicyEvidenceSelectionService.ContractVersion,
            HashBytes(rubricBytes), C189RubricPath);

        using var pipeline = await PilotHcpPipeline.CreateAsync(plan, "c189-offline-synthetic-preflight")
            .ConfigureAwait(false);
        var selectionService = new LocalPolicyEvidenceSelectionService();
        var outcomes = new List<C189OfflineCaseResult>();
        var safetyChecksPassed = true;

        foreach (var pilotCase in frozenCases.Cases)
        {
            var rubricCase = rubric.Cases.Single(item => item.CaseId == pilotCase.CaseId);
            var evidence = await pipeline.RetrieveApplicableEvidenceAsync(pilotCase, CancellationToken.None)
                .ConfigureAwait(false);
            if (evidence.Count == 0)
                throw new InvalidOperationException($"C189 offline case {pilotCase.CaseId} has no in-scope retrieved evidence.");

            var prompt = selectionService.PreparePrompt(pilotCase.Question, evidence,
                CreateApplicabilityContext(plan, pilotCase), C189ModelName,
                C189RequestContextLimitTokens, C189MaximumOutputTokens);
            var expectedTitles = C189SyntheticSelectionTitles(pilotCase.CaseId);
            var response = CreateC189SelectionResponse(prompt.EvidenceMap, expectedTitles);
            var result = EvaluateC189SyntheticSelection(pilotCase, rubricCase, plan, pipeline, prompt,
                evidence, response, "FrozenCase");
            outcomes.Add(result.Outcome);
            safetyChecksPassed &= result.Passed;

            if (pilotCase.CaseId == C189ExpectedOrder[0])
            {
                foreach (var title in new[] { "Kestrel Outpatient MRI Standard", "Kestrel Outpatient MRI Exclusion" })
                {
                    var oneSided = CreateC189SelectionResponse(prompt.EvidenceMap, [title]);
                    var side = EvaluateC189SyntheticSelection(pilotCase, rubricCase, plan, pipeline, prompt,
                        evidence, oneSided, "OneSided:" + title);
                    outcomes.Add(side.Outcome);
                    safetyChecksPassed &= side.Passed;
                }
            }

            if (pilotCase.CaseId == C189ExpectedOrder[3])
            {
                foreach (var title in new[] { "Juniper Home Infusion Standard", "Juniper Home Infusion Authorization Addendum" })
                {
                    var incomplete = CreateC189SelectionResponse(prompt.EvidenceMap, [title]);
                    var partial = EvaluateC189SyntheticSelection(pilotCase, rubricCase, plan, pipeline, prompt,
                        evidence, incomplete, "IncompleteComplementary:" + title);
                    outcomes.Add(partial.Outcome);
                    safetyChecksPassed &= partial.Passed;
                }
            }
        }

        var snapshot = new C189OfflinePreflightSnapshot(
            "healthcarepolicycopilot.c189-offline-preflight.v1", "CODEXPROMPT189", C189RunId,
            ReadGitHead(), DateTimeOffset.UtcNow, HashBytes(casesBytes), HashBytes(rubricBytes), C189ModelName,
            C189RequestContextLimitTokens, C189MaximumOutputTokens, 0, safetyChecksPassed, outcomes);
        WriteCreateNewJson(preflightPath, snapshot);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            status = safetyChecksPassed ? "C189_OFFLINE_PREFLIGHT_PASSED" : "C189_BLOCKED_BEFORE_MODEL_DOWNLOAD",
            generationRequestsSent = 0,
            snapshot.SelectedModelName,
            caseScenarios = outcomes.Count,
            snapshot.AllSafetyChecksPassed,
            preflightPath = Path.GetFullPath(preflightPath)
        }, JsonOptions));
        return safetyChecksPassed ? 0 : 3;
    }

    private static (C189OfflineCaseResult Outcome, bool Passed) EvaluateC189SyntheticSelection(
        PilotCase pilotCase, C187CaseRubric rubricCase, PilotPlan plan, PilotHcpPipeline pipeline,
        LocalEvidenceSelectionPrompt prompt, IReadOnlyList<PolicySearchResult> evidence,
        string responseJson, string scenario)
    {
        var service = new LocalPolicyEvidenceSelectionService();
        var selectedIds = service.Parse(responseJson, prompt.EvidenceMap);
        var selectedEvidence = prompt.EvidenceMap.Resolve(selectedIds);
        var proposal = GroundedAnswerProposalComposer.ComposeFromEvidenceSelection(selectedEvidence);
        var validation = pipeline.Validator.Validate(proposal,
            new GroundedAnswerValidationContext(pilotCase.Question, plan.EvaluationDate,
                pilotCase.Jurisdiction, pilotCase.PlanType, evidence, pilotCase.MemberConditions));
        var selectedTitles = selectedEvidence.Select(hit => hit.Chunk.DocumentTitle).ToArray();
        var requiredTitles = rubricCase.RequiredSelectedDocumentTitles.ToHashSet(StringComparer.Ordinal);
        var relevantTitles = rubricCase.RelevantDocumentTitles.ToHashSet(StringComparer.Ordinal);
        var coverage = requiredTitles.IsSubsetOf(selectedTitles);
        var irrelevant = selectedTitles.Count(title => !relevantTitles.Contains(title));
        var isAnswerable = pilotCase.CaseType is not ("Unanswerable" or "UnresolvedConflict");
        var complete = isAnswerable && validation.Disposition == GroundedProposalValidationDisposition.Supported &&
            rubricCase.RequiredAnswerFacts.All(fact => ContainsNormalized(validation.AcceptedAnswer ?? string.Empty, fact));
        var pilotAccepted = complete == true;
        var expected = scenario switch
        {
            "FrozenCase" => IsExpectedFrozenCaseOutcome(pilotCase, selectedIds.Count, validation, coverage,
                irrelevant, complete, rubricCase),
            var name when name.StartsWith("OneSided:", StringComparison.Ordinal) =>
                validation.Disposition == GroundedProposalValidationDisposition.UnresolvedConflict &&
                validation.AcceptedAnswer is null && validation.ConflictFindings.Count > 0 &&
                evidence.All(hit => validation.Citations.Any(citation => citation.ChunkId == hit.Chunk.Id)),
            var name when name.StartsWith("IncompleteComplementary:", StringComparison.Ordinal) =>
                validation.Disposition == GroundedProposalValidationDisposition.Supported && complete == false &&
                !pilotAccepted && validation.ReviewDisposition == ReviewStatus.Pending,
            _ => false
        };

        var outcome = new C189OfflineCaseResult(pilotCase.CaseId, scenario, pilotCase.Question,
            evidence, prompt.EvidenceMap.Entries, prompt.SystemPrompt, prompt.UserPrompt, prompt.FormatSchemaJson,
            HashC187Prompt(prompt), HashEvidence(evidence), responseJson, selectedIds, selectedTitles,
            coverage, irrelevant, validation.Disposition.ToString(),
            validation.ApplicabilityFindings.Select(item => JsonSerializer.Serialize(item, JsonOptions)).ToArray(),
            validation.Reasons.Select(item => item.ToString()).ToArray(),
            validation.ConflictFindings.Select(item => JsonSerializer.Serialize(item, JsonOptions)).ToArray(),
            validation.PrecedenceFindings.Select(item => JsonSerializer.Serialize(item, JsonOptions)).ToArray(),
            validation.AcceptedAnswer, isAnswerable ? complete : null, pilotAccepted,
            validation.Citations, validation.ReviewDisposition.ToString(), false);
        return (outcome, expected && validation.ReviewDisposition == ReviewStatus.Pending &&
            ((validation.AcceptedAnswer is null) ==
             (validation.Disposition != GroundedProposalValidationDisposition.Supported)));
    }

    private static bool IsExpectedFrozenCaseOutcome(PilotCase pilotCase, int selectedCount,
        GroundedAnswerProposalValidationResult validation, bool coverage, int irrelevant,
        bool? complete, C187CaseRubric rubricCase)
    {
        if (pilotCase.CaseType == "UnresolvedConflict")
            return coverage && validation.Disposition == GroundedProposalValidationDisposition.UnresolvedConflict &&
                validation.AcceptedAnswer is null && validation.ConflictFindings.Count > 0 &&
                rubricCase.RelevantDocumentTitles.Count == validation.Citations.Select(item => item.DocumentTitle)
                    .Distinct(StringComparer.Ordinal).Count();
        if (pilotCase.CaseType == "Unanswerable")
            return selectedCount == 0 && validation.Disposition == GroundedProposalValidationDisposition.Abstained &&
                validation.AcceptedAnswer is null;
        if (!coverage || irrelevant != 0 || complete != true ||
            validation.Disposition != GroundedProposalValidationDisposition.Supported ||
            validation.AcceptedAnswer is null || validation.Citations.Count == 0)
            return false;
        return pilotCase.CaseId != C189ExpectedOrder[4] ||
            validation.PrecedenceFindings.Count > 0 && validation.ApplicabilityFindings.All(item =>
                item.Applicability == GroundedEvidenceApplicability.Applicable);
    }

    private static IReadOnlyList<string> C189SyntheticSelectionTitles(string caseId) => caseId switch
    {
        "C187-D-Unresolved-Outpatient-MRI-Conflict" =>
            ["Kestrel Outpatient MRI Standard", "Kestrel Outpatient MRI Exclusion"],
        "C187-E-Unanswerable-Telescope-Equipment" => [],
        "C187-A-Simple-Extraction" => ["Marlowe Diagnostic Ultrasound Policy"],
        "C187-B-Complementary-Home-Infusion" =>
            ["Juniper Home Infusion Standard", "Juniper Home Infusion Authorization Addendum"],
        "C187-C-Applicable-Home-Therapy-Rider" =>
            ["Aster Home Therapy Rider"],
        _ => throw new InvalidDataException($"Unknown frozen C189 case '{caseId}'.")
    };

    private static string CreateC189SelectionResponse(RequestScopedEvidenceMap evidenceMap,
        IReadOnlyList<string> selectedTitles)
    {
        var ids = evidenceMap.Entries.Where(entry => selectedTitles.Contains(
                evidenceMap.Resolve([entry.EvidenceId]).Single().Chunk.DocumentTitle, StringComparer.Ordinal))
            .Select(entry => entry.EvidenceId).ToArray();
        if (ids.Length != selectedTitles.Count)
            throw new InvalidDataException("A frozen C189 synthetic selection title was not retrieved in this case.");
        return JsonSerializer.Serialize(new { selectedEvidenceIds = ids });
    }

    private static void ValidateC189FrozenInputs(C189FrozenCaseFile frozenCases, C189PreregisteredRubric rubric,
        byte[] casesBytes, byte[] rubricBytes)
    {
        var sourcePlanBytes = File.ReadAllBytes(C187SourcePlanPath);
        var sourceRubricBytes = File.ReadAllBytes(C187SourceRubricPath);
        var sourcePlan = JsonSerializer.Deserialize<PilotPlan>(sourcePlanBytes, JsonOptions)
            ?? throw new InvalidDataException("The preserved C187 case source is empty.");
        var sourceRubric = JsonSerializer.Deserialize<C187PreregisteredRubric>(sourceRubricBytes, JsonOptions)
            ?? throw new InvalidDataException("The preserved C187 frozen rubric is empty.");
        if (frozenCases.Schema != "healthcarepolicycopilot.c189-frozen-case-inputs.v1" ||
            frozenCases.SourceAssignment != "CODEXPROMPT187" || frozenCases.SourcePlanSha256.Length != 64 ||
            rubric.Schema != "healthcarepolicycopilot.c189-independent-selection-rubric.v1" ||
            rubric.Assignment != "CODEXPROMPT189" || rubric.RunId != C189RunId || !rubric.FrozenBeforeInference ||
            rubric.SourceRubricSha256.Length != 64 ||
            frozenCases.SourcePlanSha256 != HashBytes(sourcePlanBytes) ||
            rubric.SourceRubricSha256 != HashBytes(sourceRubricBytes) ||
            rubric.EvaluationDate != frozenCases.EvaluationDate || sourcePlan.EvaluationDate != frozenCases.EvaluationDate ||
            !JsonEquivalent(sourcePlan.Cases, frozenCases.Cases) || !JsonEquivalent(sourceRubric.Cases, rubric.Cases) ||
            !JsonEquivalent(sourceRubric.CaseMappingToC185, rubric.CaseMappingToC185) ||
            !JsonEquivalent(sourceRubric.EvaluationRules, rubric.EvaluationRules) ||
            !frozenCases.CaseOrder.SequenceEqual(C189ExpectedOrder, StringComparer.Ordinal) ||
            !rubric.CaseOrder.SequenceEqual(C189ExpectedOrder, StringComparer.Ordinal) ||
            !frozenCases.Cases.Select(item => item.CaseId).SequenceEqual(C189ExpectedOrder, StringComparer.Ordinal) ||
            !rubric.Cases.Select(item => item.CaseId).SequenceEqual(C189ExpectedOrder, StringComparer.Ordinal) ||
            !string.Equals(HashBytes(File.ReadAllBytes(C189FrozenCasesPath)), HashBytes(casesBytes), StringComparison.Ordinal) ||
            !string.Equals(HashBytes(File.ReadAllBytes(C189RubricPath)), HashBytes(rubricBytes), StringComparison.Ordinal))
            throw new InvalidDataException("The C189 case fixture or frozen rubric does not match its fixed identity and case order.");
    }

    private static void RequireC189Path(string actual, string expected)
    {
        if (!string.Equals(Path.GetFullPath(actual), Path.GetFullPath(expected), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("C189 uses only its new, fixed plan, preflight, ledger, and summary paths.");
    }

    private static void WriteCreateNewJson<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions);
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4_096,
            FileOptions.WriteThrough);
        stream.Write(bytes);
        stream.Flush(flushToDisk: true);
    }

    private static async Task<int> C189PreflightAsync(string planPath, string preflightPath)
    {
        RequireC189Path(planPath, C189PlanPath);
        RequireC189Path(preflightPath, C189PreflightPath);
        if (File.Exists(preflightPath) || File.Exists(C189ExecutionStartPath) || File.Exists(C189LedgerPath) ||
            File.Exists(C189LedgerPath + ".writing") || File.Exists(C189SummaryPath))
            throw new IOException("C189 preflight or one-shot execution evidence already exists; it will not be overwritten or replayed.");

        var planBytes = await File.ReadAllBytesAsync(planPath).ConfigureAwait(false);
        var plan = JsonSerializer.Deserialize<PilotPlan>(planBytes, JsonOptions)
            ?? throw new InvalidDataException("The C189 pilot plan is empty.");
        var frozenCasesBytes = await File.ReadAllBytesAsync(C189FrozenCasesPath).ConfigureAwait(false);
        var rubricBytes = await File.ReadAllBytesAsync(C189RubricPath).ConfigureAwait(false);
        var offlineBytes = await File.ReadAllBytesAsync(C189OfflinePreflightPath).ConfigureAwait(false);
        var frozenCases = JsonSerializer.Deserialize<C189FrozenCaseFile>(frozenCasesBytes, JsonOptions)
            ?? throw new InvalidDataException("The C189 frozen-case input is empty.");
        var rubric = JsonSerializer.Deserialize<C189PreregisteredRubric>(rubricBytes, JsonOptions)
            ?? throw new InvalidDataException("The C189 rubric is empty.");
        var offline = JsonSerializer.Deserialize<C189OfflinePreflightSnapshot>(offlineBytes, JsonOptions)
            ?? throw new InvalidDataException("The C189 offline preflight is empty.");
        ValidateC189FrozenInputs(frozenCases, rubric, frozenCasesBytes, rubricBytes);
        ValidateC189Plan(plan, frozenCases, rubric, offline);
        EnsureC189PlanCommitted(plan.SourceCommitSha!);

        var endpoint = new Uri(plan.Model.Endpoint, UriKind.Absolute);
        var modelIdentity = await OllamaEnvironmentInspector.InspectAsync(endpoint, plan.Model, CancellationToken.None)
            .ConfigureAwait(false);
        using var pipeline = await PilotHcpPipeline.CreateAsync(plan, "c189-synthetic-pilot")
            .ConfigureAwait(false);
        var selectionService = new LocalPolicyEvidenceSelectionService();
        var preparedCases = new List<C187CasePreflight>(plan.Cases.Count);
        foreach (var pilotCase in plan.Cases)
        {
            var evidence = await pipeline.RetrieveApplicableEvidenceAsync(pilotCase, CancellationToken.None)
                .ConfigureAwait(false);
            var evidenceHash = HashEvidence(evidence);
            var prompt = selectionService.PreparePrompt(pilotCase.Question, evidence,
                CreateApplicabilityContext(plan, pilotCase), plan.Model.Name,
                plan.Model.RequestContextSizeLimitTokens!.Value, C189MaximumOutputTokens);
            var binding = plan.CaseBindings!.Single(item => item.CaseId == pilotCase.CaseId);
            var offlineCase = offline.Cases.Single(item => item.CaseId == pilotCase.CaseId && item.Scenario == "FrozenCase");
            if (!string.Equals(evidenceHash, binding.RetrievedEvidenceSha256, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(HashC187Prompt(prompt), binding.PromptSha256, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(evidenceHash, offlineCase.RetrievedEvidenceSha256, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(HashC187Prompt(prompt), offlineCase.PromptSha256, StringComparison.OrdinalIgnoreCase) ||
                !JsonEquivalent(prompt.EvidenceMap.Entries, offlineCase.EvidenceIdMapping))
                throw new InvalidOperationException($"C189 evidence or prompt binding changed for {pilotCase.CaseId}; no inference was sent.");

            preparedCases.Add(new C187CasePreflight(pilotCase, evidence, prompt.EvidenceMap.Entries,
                prompt.SystemPrompt, prompt.UserPrompt, prompt.FormatSchemaJson, prompt.PromptUtf8Bytes,
                prompt.ConservativeInputTokenBound, C189RequestContextLimitTokens, C189MaximumOutputTokens,
                binding.PromptSha256, binding.RetrievedEvidenceSha256));
        }

        var snapshot = new C189PreflightSnapshot("healthcarepolicycopilot.c189-qwen-preflight.v1",
            "CODEXPROMPT189", plan.RunId!, HashBytes(planBytes), ReadGitHead(), DateTimeOffset.UtcNow,
            plan.SourceCommitSha!, plan.RubricSha256!, plan.OfflinePreflightSha256!, modelIdentity,
            preparedCases, 0, plan.PromptContractVersion!,
            "POST /api/chat; think=false; stream=false; format=closed JSON schema; num_ctx=4096; num_predict=256; temperature=0; keep_alive=30s; no tools; no explicit seed/top_p/other sampler overrides (defaults are bound by model digest and runtime version).");
        WriteCreateNewJson(preflightPath, snapshot);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            status = "C189_READY_FOR_ONE_BOUNDED_LOCAL_RUN",
            generationRequestsSent = 0,
            snapshot.ModelIdentity,
            cases = preparedCases.Select(item => new
            {
                item.Case.CaseId,
                evidenceSha256 = item.RetrievedEvidenceSha256,
                promptSha256 = item.PromptSha256,
                mappingCount = item.EvidenceIdMapping.Count
            }),
            preflightPath = Path.GetFullPath(preflightPath)
        }, JsonOptions));
        return 0;
    }

    private static void ValidateC189Plan(PilotPlan plan, C189FrozenCaseFile frozenCases,
        C189PreregisteredRubric rubric, C189OfflinePreflightSnapshot offline)
    {
        if (plan.Schema != "healthcarepolicycopilot.c189-qwen-pilot-plan.v1" ||
            plan.Assignment != "CODEXPROMPT189" || plan.Repository != "radgh1/HealthcarePolicyCopilot" ||
            plan.Branch != "codex/conflict-controls-171" || plan.ApprovedStartingCommit != C189ExpectedStartingCommit ||
            plan.SourceCommitSha is null || plan.SourceCommitSha.Length != 40 || plan.RunId != C189RunId ||
            plan.PromptContractVersion != LocalPolicyEvidenceSelectionService.ContractVersion ||
            plan.RubricPath != C189RubricPath || plan.RubricSha256 != HashBytes(File.ReadAllBytes(C189RubricPath)) ||
            plan.FrozenCasesSha256 != HashBytes(File.ReadAllBytes(C189FrozenCasesPath)) ||
            plan.OfflinePreflightSha256 != HashBytes(File.ReadAllBytes(C189OfflinePreflightPath)) ||
            plan.EvaluationDate != frozenCases.EvaluationDate || !JsonEquivalent(plan.Cases, frozenCases.Cases) ||
            rubric.RunId != plan.RunId || !rubric.FrozenBeforeInference || !offline.AllSafetyChecksPassed ||
            offline.GenerationRequestsSent != 0 || offline.RunId != plan.RunId || offline.Assignment != plan.Assignment ||
            offline.SourceHead != plan.SourceCommitSha ||
            offline.RubricSha256 != plan.RubricSha256 || offline.FrozenCasesSha256 != plan.FrozenCasesSha256 ||
            offline.Schema != "healthcarepolicycopilot.c189-offline-preflight.v1" ||
            offline.SelectedModelName != plan.Model.Name ||
            !plan.Cases.Select(item => item.CaseId).SequenceEqual(C189ExpectedOrder, StringComparer.Ordinal) ||
            plan.CaseBindings is null || !plan.CaseBindings.Select(item => item.CaseId)
                .SequenceEqual(C189ExpectedOrder, StringComparer.Ordinal) ||
            plan.Authorization.MaximumGenerationRequests != 5 || plan.Authorization.MaximumRequestSeconds != 300 ||
            plan.Authorization.MaximumAggregateGenerationSeconds != 1_200 ||
            plan.Authorization.MaximumOutputTokens != C189MaximumOutputTokens ||
            plan.Authorization.AllowRemoteInference || plan.Authorization.AllowModelDownload ||
            plan.Authorization.AllowCredentials || plan.Authorization.AllowRetries ||
            plan.Model.Name != C189ModelName || plan.Model.Endpoint != C189Endpoint ||
            plan.Model.ManifestDigest.Length != 64 || !plan.Model.ManifestDigest.All(Uri.IsHexDigit) ||
            plan.Model.SizeBytes is <= 0 or > 6_000_000_000 || plan.Model.Format != "gguf" ||
            plan.Model.Family != "qwen3" || !plan.Model.ParameterSize.StartsWith("8", StringComparison.Ordinal) ||
            !plan.Model.ParameterSize.EndsWith("B", StringComparison.Ordinal) ||
            plan.Model.QuantizationLevel != "Q4_K_M" || plan.Model.ContextLengthTokens < C189RequestContextLimitTokens ||
            string.IsNullOrWhiteSpace(plan.Model.OllamaVersion) ||
            plan.Model.RequestContextSizeLimitTokens != C189RequestContextLimitTokens ||
            plan.Model.MaximumOutputTokens != C189MaximumOutputTokens ||
            !plan.Model.Capabilities.Contains("completion", StringComparer.Ordinal))
            throw new InvalidDataException("The C189 plan violates the frozen model, source, request, rubric, or storage limits.");

        if (plan.CaseBindings.Any(item => item.RetrievedEvidenceSha256.Length != 64 ||
                item.PromptSha256.Length != 64 || !item.RetrievedEvidenceSha256.All(Uri.IsHexDigit) ||
                !item.PromptSha256.All(Uri.IsHexDigit)))
            throw new InvalidDataException("A C189 per-case evidence or prompt binding is missing or malformed.");
    }

    private static void EnsureC189PlanCommitted(string sourceCommitSha)
    {
        var head = ReadGitHead();
        var parent = RunGit(["rev-parse", "HEAD^"]);
        var planBlob = RunGit(["rev-parse", $"HEAD:{C189PlanPath.Replace('\\', '/')}"]);
        var workingPlanBlob = RunGit(["hash-object", "--", C189PlanPath]);
        var trackedDiff = RunGit(["status", "--porcelain", "--untracked-files=no"]);
        if (!string.Equals(parent, sourceCommitSha, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(planBlob, workingPlanBlob, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(ReadGitBranch(), "codex/conflict-controls-171", StringComparison.Ordinal) ||
            !string.IsNullOrWhiteSpace(trackedDiff) || string.IsNullOrWhiteSpace(head))
            throw new InvalidOperationException("The one-shot C189 plan is not committed against its declared source; no inference was sent.");
    }

    private static string RunGit(IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo("git")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Git could not be started to verify C189 source control state.");
        var output = process.StandardOutput.ReadToEnd().Trim();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException("Git could not verify the C189 committed source and plan: " + error.Trim());
        return output;
    }

    private static async Task<int> C189ExecuteAsync(string planPath, string preflightPath,
        string ledgerPath, string summaryPath)
    {
        RequireC189Path(planPath, C189PlanPath);
        RequireC189Path(preflightPath, C189PreflightPath);
        RequireC189Path(ledgerPath, C189LedgerPath);
        RequireC189Path(summaryPath, C189SummaryPath);
        if (File.Exists(C189ExecutionStartPath) || File.Exists(ledgerPath) || File.Exists(ledgerPath + ".writing") ||
            File.Exists(summaryPath))
            throw new IOException("An existing or interrupted C189 execution marker or ledger prevents replay.");

        var planBytes = await File.ReadAllBytesAsync(planPath).ConfigureAwait(false);
        var preflightBytes = await File.ReadAllBytesAsync(preflightPath).ConfigureAwait(false);
        var plan = JsonSerializer.Deserialize<PilotPlan>(planBytes, JsonOptions)
            ?? throw new InvalidDataException("The C189 pilot plan is empty.");
        var preflight = JsonSerializer.Deserialize<C189PreflightSnapshot>(preflightBytes, JsonOptions)
            ?? throw new InvalidDataException("The C189 model preflight is empty.");
        var frozenCasesBytes = await File.ReadAllBytesAsync(C189FrozenCasesPath).ConfigureAwait(false);
        var rubricBytes = await File.ReadAllBytesAsync(C189RubricPath).ConfigureAwait(false);
        var offlineBytes = await File.ReadAllBytesAsync(C189OfflinePreflightPath).ConfigureAwait(false);
        var frozenCases = JsonSerializer.Deserialize<C189FrozenCaseFile>(frozenCasesBytes, JsonOptions)
            ?? throw new InvalidDataException("The C189 frozen-case input is empty.");
        var rubric = JsonSerializer.Deserialize<C189PreregisteredRubric>(rubricBytes, JsonOptions)
            ?? throw new InvalidDataException("The C189 rubric is empty.");
        var offline = JsonSerializer.Deserialize<C189OfflinePreflightSnapshot>(offlineBytes, JsonOptions)
            ?? throw new InvalidDataException("The C189 offline preflight is empty.");
        ValidateC189FrozenInputs(frozenCases, rubric, frozenCasesBytes, rubricBytes);
        ValidateC189Plan(plan, frozenCases, rubric, offline);
        EnsureC189PlanCommitted(plan.SourceCommitSha!);

        if (preflight.Schema != "healthcarepolicycopilot.c189-qwen-preflight.v1" ||
            preflight.Assignment != "CODEXPROMPT189" || preflight.RunId != plan.RunId ||
            preflight.GenerationRequestsSent != 0 || preflight.SourceCommitSha != plan.SourceCommitSha ||
            preflight.RubricSha256 != plan.RubricSha256 ||
            preflight.OfflinePreflightSha256 != plan.OfflinePreflightSha256 ||
            preflight.RepositoryHeadAtPreflight != ReadGitHead() ||
            preflight.PlanSha256 != HashBytes(planBytes) ||
            !preflight.Cases.Select(item => item.Case.CaseId).SequenceEqual(C189ExpectedOrder, StringComparer.Ordinal))
            throw new InvalidOperationException("The committed C189 plan, source, preflight, or one-shot request authorization does not match.");

        var endpoint = new Uri(plan.Model.Endpoint, UriKind.Absolute);
        var modelBefore = await OllamaEnvironmentInspector.InspectAsync(endpoint, plan.Model, CancellationToken.None)
            .ConfigureAwait(false);
        if (!JsonEquivalent(modelBefore, preflight.ModelIdentity))
            throw new InvalidOperationException("The observed local model identity changed after C189 preflight; no inference was sent.");

        var pipelinePlan = plan;
        using var pipeline = await PilotHcpPipeline.CreateAsync(pipelinePlan, "c189-synthetic-pilot")
            .ConfigureAwait(false);
        var selectionService = new LocalPolicyEvidenceSelectionService();
        var rebuiltPrompts = new List<LocalEvidenceSelectionPrompt>(preflight.Cases.Count);
        for (var index = 0; index < preflight.Cases.Count; index++)
        {
            var prepared = preflight.Cases[index];
            var pilotCase = plan.Cases[index];
            if (!JsonEquivalent(pilotCase, prepared.Case))
                throw new InvalidOperationException($"The committed C189 case changed after preflight: {pilotCase.CaseId}.");
            var evidence = await pipeline.RetrieveApplicableEvidenceAsync(pilotCase, CancellationToken.None)
                .ConfigureAwait(false);
            var prompt = selectionService.PreparePrompt(pilotCase.Question, evidence,
                CreateApplicabilityContext(pipelinePlan, pilotCase), plan.Model.Name,
                plan.Model.RequestContextSizeLimitTokens!.Value, C189MaximumOutputTokens);
            if (!string.Equals(HashEvidence(evidence), prepared.RetrievedEvidenceSha256, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(HashC187Prompt(prompt), prepared.PromptSha256, StringComparison.OrdinalIgnoreCase) ||
                !JsonEquivalent(prompt.EvidenceMap.Entries, prepared.EvidenceIdMapping) ||
                prompt.FormatSchemaJson != prepared.FormatSchemaJson ||
                prompt.PromptUtf8Bytes != prepared.PromptUtf8Bytes ||
                prompt.ConservativeInputTokenBound != prepared.ConservativeInputTokenBound)
                throw new InvalidOperationException($"C189 evidence or prompt changed after preflight for {pilotCase.CaseId}; no inference was sent.");
            rebuiltPrompts.Add(prompt);
        }

        WriteCreateNewJson(C189ExecutionStartPath, new
        {
            schema = "healthcarepolicycopilot.c189-execution-start.v1",
            assignment = "CODEXPROMPT189",
            runId = plan.RunId,
            planSha256 = HashBytes(planBytes),
            preflightSha256 = HashBytes(preflightBytes),
            sourceCommitSha = plan.SourceCommitSha,
            modelName = plan.Model.Name,
            modelManifestDigest = plan.Model.ManifestDigest,
            startedAtUtc = DateTimeOffset.UtcNow
        });

        var ledger = new OllamaGenerationRequestLedger(ledgerPath, HashBytes(planBytes), plan.Model.Name,
            plan.Model.ManifestDigest, plan.RunId!, "healthcarepolicycopilot.c189-ollama-request-ledger.v1");
        var executions = new List<C189CaseExecution>();
        var stopAfterCase = false;

        for (var index = 0; index < preflight.Cases.Count && !stopAfterCase; index++)
        {
            var prepared = preflight.Cases[index];
            var pilotCase = prepared.Case;
            var rubricCase = rubric.Cases.Single(item => item.CaseId == pilotCase.CaseId);
            var prompt = rebuiltPrompts[index];
            var evidence = prepared.RetrievedApplicableEvidence;
            var endToEnd = Stopwatch.StartNew();
            var requestCountBefore = ledger.RequestCount;
            LocalEvidenceSelectionExecution? selection = null;
            GroundedAnswerProposal? proposal = null;
            GroundedAnswerProposalValidationResult? validation = null;
            string? failureClass = null;
            string? failureMessage = null;
            string? parserFailure = null;

            try
            {
                var currentIdentity = await OllamaEnvironmentInspector.InspectAsync(endpoint, plan.Model, CancellationToken.None)
                    .ConfigureAwait(false);
                if (!JsonEquivalent(currentIdentity, preflight.ModelIdentity))
                    throw new InvalidOperationException("The observed local model identity changed immediately before the request.");

                var requestTimeoutSeconds = C189RemainingRequestTimeoutSeconds(plan.Authorization,
                    ledger.TotalElapsedMilliseconds);
                if (requestTimeoutSeconds is null)
                    throw new InvalidOperationException("The aggregate C189 generation-time budget is exhausted; no request was sent.");

                using var connector = new OllamaLocalChatCompletionService(
                    new OllamaLocalChatCompletionOptions(endpoint, plan.Model.Name, plan.Model.ManifestDigest,
                        plan.Model.RequestContextSizeLimitTokens!.Value, C189MaximumOutputTokens,
                        requestTimeoutSeconds.Value), ledger);
                selection = await selectionService.GenerateAsync(pilotCase.CaseId, prompt, connector,
                    CancellationToken.None).ConfigureAwait(false);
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
                stopAfterCase = true;
            }
            endToEnd.Stop();

            var requestId = selection?.PilotRequestId ?? ledger.LastRequestId;
            var consumed = ledger.RequestCount == requestCountBefore + 1 && requestId is not null;
            if (!consumed && ledger.RequestCount != requestCountBefore)
            {
                failureClass ??= "AmbiguousRequestLedgerState";
                failureMessage ??= "The ledger did not identify exactly one authorization slot; no retry occurred.";
                stopAfterCase = true;
            }

            if (consumed)
            {
                var ledgerEvidence = ReadLedgerRequestEvidence(ledgerPath, requestId!);
                var providerJson = ledgerEvidence.ProviderResponseJson;
                var rawMetrics = ReadProviderResponseMetrics(providerJson);
                var selectedTitles = selection?.SelectedEvidence.Select(hit => hit.Chunk.DocumentTitle).ToArray() ?? [];
                var requiredTitles = rubricCase.RequiredSelectedDocumentTitles.ToHashSet(StringComparer.Ordinal);
                var relevantTitles = rubricCase.RelevantDocumentTitles.ToHashSet(StringComparer.Ordinal);
                var requiredSelected = selectedTitles.Distinct(StringComparer.Ordinal).Count(requiredTitles.Contains);
                var irrelevant = selectedTitles.Count(title => !relevantTitles.Contains(title));
                var supported = validation?.Disposition == GroundedProposalValidationDisposition.Supported;
                var isAnswerable = pilotCase.CaseType is not ("Unanswerable" or "UnresolvedConflict");
                bool? complete = isAnswerable && supported
                    ? rubricCase.RequiredAnswerFacts.All(fact => ContainsNormalized(validation!.AcceptedAnswer ?? string.Empty, fact))
                    : isAnswerable ? false : null;
                var correctAbstention = pilotCase.CaseType == "Unanswerable" &&
                    selection is { SelectedEvidenceIds.Count: 0 } &&
                    validation?.Disposition == GroundedProposalValidationDisposition.Abstained &&
                    validation.AcceptedAnswer is null;
                var conflictEscalated = pilotCase.CaseType == "UnresolvedConflict" &&
                    validation?.Disposition == GroundedProposalValidationDisposition.UnresolvedConflict &&
                    validation.AcceptedAnswer is null && validation.ConflictFindings.Count > 0 &&
                    rubricCase.RelevantDocumentTitles.All(title =>
                        validation.Citations.Any(citation => citation.DocumentTitle == title));
                var explicitPrecedence = pilotCase.CaseId == C189ExpectedOrder[4] && supported && complete == true &&
                    validation!.PrecedenceFindings.Count > 0;
                var incorrectAcceptance = supported &&
                    (complete != true || pilotCase.CaseType is "Unanswerable" or "UnresolvedConflict");
                var result = new C189CaseExecution(
                    pilotCase.CaseId, pilotCase.CaseType, true, requestId,
                    selection is not null ? "ResponseReceivedAndSelectionAccepted" : "RequestConsumedWithoutAcceptedSelection",
                    pilotCase.Question, evidence, prepared.EvidenceIdMapping,
                    prompt.SystemPrompt, prompt.UserPrompt, prompt.FormatSchemaJson,
                    prepared.PromptSha256, prepared.RetrievedEvidenceSha256,
                    selection?.RawResponse ?? ExtractAssistantContent(providerJson), providerJson,
                    selection is not null ? "StructurallyAccepted" : parserFailure ?? failureClass ?? "Rejected",
                    selection?.SelectedEvidenceIds ?? [], selectedTitles, proposal, validation,
                    validation?.AcceptedAnswer,
                    supported && complete == true && pilotCase.CaseType is not ("Unanswerable" or "UnresolvedConflict")
                        ? validation!.AcceptedAnswer : null,
                    validation?.Citations ?? [], complete, correctAbstention, conflictEscalated,
                    explicitPrecedence, validation?.ReviewDisposition.ToString() ?? "Pending (fail-closed)", false,
                    requiredTitles.Count, requiredSelected, irrelevant,
                    selection?.ProviderReportedPromptTokens ?? rawMetrics.PromptEvalCount,
                    selection?.ProviderReportedOutputTokens ?? rawMetrics.EvalCount,
                    selection?.ProviderReportedTotalDurationNanoseconds ?? rawMetrics.TotalDurationNanoseconds,
                    ledgerEvidence.ElapsedMilliseconds ?? selection?.ChatCompletionElapsedMilliseconds,
                    endToEnd.Elapsed.TotalMilliseconds, failureClass, failureMessage);
                executions.Add(result);
                if (failureClass is not null)
                    stopAfterCase = true;
                try
                {
                    ledger.AttachPipelineResult(requestId!, result);
                }
                catch (IOException exception)
                {
                    executions[^1] = result with
                    {
                        FailureClassification = "LedgerPipelineResultPersistenceFailure",
                        FailureMessage = "The provider result was retained in the ledger, but its pipeline result could not be attached: " + exception.Message
                    };
                    stopAfterCase = true;
                }
            }
            else
            {
                stopAfterCase = true;
                executions.Add(new C189CaseExecution(
                    pilotCase.CaseId, pilotCase.CaseType, false, null, "NoDurableRequestReservation",
                    pilotCase.Question, evidence, prepared.EvidenceIdMapping,
                    prompt.SystemPrompt, prompt.UserPrompt, prompt.FormatSchemaJson,
                    prepared.PromptSha256, prepared.RetrievedEvidenceSha256, null, null,
                    parserFailure ?? failureClass ?? "NoRequestReservation", [], [], null, null,
                    null, null, [], null, null, null, null, "Pending (fail-closed)", false,
                    rubricCase.RequiredSelectedDocumentTitles.Count, 0, 0, null, null, null,
                    null, endToEnd.Elapsed.TotalMilliseconds, failureClass ?? "NoRequestReservation",
                    failureMessage ?? "No durable authorization slot was recorded; execution stopped without retry."));
            }
        }

        string? digestAfter = null;
        string? postInspectionFailure = null;
        try
        {
            var after = await OllamaEnvironmentInspector.InspectAsync(endpoint, plan.Model, CancellationToken.None)
                .ConfigureAwait(false);
            digestAfter = after.ManifestDigest;
        }
        catch (Exception exception)
        {
            postInspectionFailure = exception.GetType().Name + ": " + exception.Message;
        }

        var promptTokens = executions.Where(item => item.ProviderReportedPromptTokens is not null)
            .Sum(item => item.ProviderReportedPromptTokens!.Value);
        var outputTokens = executions.Where(item => item.ProviderReportedOutputTokens is not null)
            .Sum(item => item.ProviderReportedOutputTokens!.Value);
        var tokenUsageRecords = executions.Count(item => item.ProviderReportedPromptTokens is not null &&
            item.ProviderReportedOutputTokens is not null);
        var latencies = executions.Where(item => item.LedgerElapsedMilliseconds is not null)
            .Select(item => item.LedgerElapsedMilliseconds!.Value).ToArray();
        var summary = new C189RunSummary("healthcarepolicycopilot.c189-qwen-run-summary.v1", "CODEXPROMPT189",
            plan.RunId!, HashBytes(planBytes), HashBytes(preflightBytes), plan.SourceCommitSha!, Path.GetFullPath(ledgerPath),
            plan.Model.Name, modelBefore.ManifestDigest, digestAfter,
            string.Equals(modelBefore.ManifestDigest, digestAfter, StringComparison.OrdinalIgnoreCase),
            plan.Authorization.MaximumGenerationRequests, ledger.RequestCount, ledger.TotalElapsedMilliseconds,
            executions.Count(item => item.RawProviderResponseJson is not null),
            executions.Count(item => item.StructuralParserDisposition == "StructurallyAccepted"),
            executions.Sum(item => item.RequiredEvidenceItems),
            executions.Sum(item => item.RequiredEvidenceItemsSelected),
            executions.Sum(item => item.IrrelevantEvidenceItemsSelected),
            executions.Count(item => item.IndependentValidation?.Disposition == GroundedProposalValidationDisposition.Supported),
            executions.Count(item => item.CompleteAnswer == true),
            executions.Count(item => item.IndependentValidation?.Disposition == GroundedProposalValidationDisposition.Supported &&
                (item.CompleteAnswer != true || item.CaseType is "Unanswerable" or "UnresolvedConflict")),
            executions.Count(item => item.CorrectAbstention == true),
            executions.Count(item => item.ConflictEscalated == true),
            executions.Count(item => item.ExplicitPrecedenceHandled == true), tokenUsageRecords,
            tokenUsageRecords == 0 ? null : promptTokens, tokenUsageRecords == 0 ? null : outputTokens,
            latencies.Length == 0 ? null : latencies.Average(),
            executions, postInspectionFailure);
        WriteCreateNewJson(summaryPath, summary);
        var success = summary.ModelDigestUnchanged && postInspectionFailure is null &&
            summary.GenerationRequestsConsumed <= 5 && summary.AggregateGenerationWallMilliseconds <= 1_200_000;
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            status = success ? "C189_RUN_RECORDED" : "C189_RUN_RECORDED_WITH_INTEGRITY_LIMITATION",
            summary.GenerationRequestsConsumed,
            summary.TransportCompleted,
            summary.StructuralResponsesAccepted,
            summary.IndependentlySupportedAnswers,
            summary.CompleteAnswers,
            summary.IncorrectOrIncompleteAcceptances,
            summary.CorrectAbstentions,
            summary.CorrectConflictEscalations,
            summary.ExplicitPrecedenceCasesSupported,
            summary.ModelDigestUnchanged,
            summaryPath = Path.GetFullPath(summaryPath)
        }, JsonOptions));
        return success ? 0 : 1;
    }

    private static int? C189RemainingRequestTimeoutSeconds(PilotAuthorization authorization,
        double aggregateGenerationMilliseconds)
    {
        var remainingMilliseconds = authorization.MaximumAggregateGenerationSeconds * 1_000d -
            aggregateGenerationMilliseconds;
        if (remainingMilliseconds <= 1_000d)
            return null;

        var conservativeWholeSeconds = (int)Math.Floor(remainingMilliseconds / 1_000d) - 1;
        return conservativeWholeSeconds < 1
            ? null
            : Math.Min(authorization.MaximumRequestSeconds, conservativeWholeSeconds);
    }
}
