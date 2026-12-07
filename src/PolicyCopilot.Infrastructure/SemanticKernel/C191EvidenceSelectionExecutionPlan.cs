using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using PolicyCopilot.Application.Interfaces;
using PolicyCopilot.Application.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace PolicyCopilot.Infrastructure.SemanticKernel;

public sealed record C191ApprovedCase(
    string CaseId,
    string Question,
    string Jurisdiction,
    string PlanType,
    IReadOnlyList<ExplicitMemberCondition>? MemberConditions);

public sealed record C191ApprovedDocument(
    string Title,
    string Jurisdiction,
    string PlanType,
    DateOnly? EffectiveDate,
    DateOnly? ExpirationDate,
    string ContentSha256);

public sealed record C191ExecutionPlan(
    string Schema,
    string RunId,
    string SourceCommit,
    string AuthorizationReference,
    string AuthorizationPromptSha256,
    string ModelName,
    string ConfiguredModelDigest,
    string ObservedManifestDigest,
    string PromptContractVersion,
    int MaximumContextTokens,
    int MaximumOutputTokens,
    int MaximumRequests,
    int MaximumRequestSeconds,
    int MaximumAggregateSeconds,
    IReadOnlyList<C191ApprovedCase> Cases,
    IReadOnlyList<C191ApprovedDocument> Documents);

public sealed record C191LiveEvidenceSelectionHostOptions(
    Uri ApiListenAddress,
    Uri WebAddress,
    Uri OllamaEndpoint,
    string PlanPath,
    string LedgerPath,
    string SourceCommit,
    string PlanSha256,
    C191ExecutionPlan Plan);

public sealed class C191EvidenceSelectionExecutionPlan : IEvidenceSelectionExecutionPlan,
    IC191SyntheticDocumentAuthorizationDiagnostics
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly C191ExecutionPlan _plan;

    public C191EvidenceSelectionExecutionPlan(C191ExecutionPlan plan) => _plan = plan;

    public EvidenceSelectionExecutionAuthorization Authorize(
        bool operatorIntent,
        EvaluatePolicyQuestionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!operatorIntent)
            return new(false, null, "OperatorExecutionIntentRequired");

        var item = _plan.Cases.SingleOrDefault(candidate =>
            string.Equals(candidate.CaseId, request.ExperimentalExecutionCaseId, StringComparison.Ordinal));
        if (item is null ||
            !string.Equals(item.Question, request.Question, StringComparison.Ordinal) ||
            !string.Equals(item.Jurisdiction, request.Jurisdiction, StringComparison.Ordinal) ||
            !string.Equals(item.PlanType, request.PlanType, StringComparison.Ordinal) ||
            !SameConditions(item.MemberConditions, request.MemberConditions))
            return new(false, null, "RequestIsOutsideTheOwnerApprovedExecutionPlan");

        return new(true, item.CaseId, "OwnerApprovedBoundedCase");
    }

    public bool IsApprovedSyntheticDocument(string title, string jurisdiction, string planType,
        DateOnly? effectiveDate, DateOnly? expirationDate, string contentSha256) =>
        _plan.Documents.Any(document =>
            string.Equals(document.Title, title, StringComparison.Ordinal) &&
            string.Equals(document.Jurisdiction, jurisdiction, StringComparison.Ordinal) &&
            string.Equals(document.PlanType, planType, StringComparison.Ordinal) &&
            document.EffectiveDate == effectiveDate &&
            document.ExpirationDate == expirationDate &&
            string.Equals(document.ContentSha256, contentSha256, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<string> GetSyntheticDocumentAuthorizationFailurePredicates(
        string title, string jurisdiction, string planType, DateOnly? effectiveDate,
        DateOnly? expirationDate, string contentSha256)
    {
        var failures = new List<string>();
        if (!_plan.Documents.Any(document => string.Equals(document.Title, title, StringComparison.Ordinal)))
            failures.Add("title");
        if (!_plan.Documents.Any(document => string.Equals(document.Jurisdiction, jurisdiction, StringComparison.Ordinal)))
            failures.Add("jurisdiction");
        if (!_plan.Documents.Any(document => string.Equals(document.PlanType, planType, StringComparison.Ordinal)))
            failures.Add("planType");
        if (!_plan.Documents.Any(document => document.EffectiveDate == effectiveDate))
            failures.Add("effectiveDate");
        if (!_plan.Documents.Any(document => document.ExpirationDate == expirationDate))
            failures.Add("expirationDate");
        if (!_plan.Documents.Any(document => string.Equals(document.ContentSha256, contentSha256,
                StringComparison.OrdinalIgnoreCase)))
            failures.Add("contentSha256");
        if (failures.Count == 0 && !IsApprovedSyntheticDocument(title, jurisdiction, planType,
                effectiveDate, expirationDate, contentSha256))
            failures.Add("approvedDocumentTuple");
        return failures;
    }

    private static bool SameConditions(IReadOnlyList<ExplicitMemberCondition>? expected,
        IReadOnlyList<ExplicitMemberCondition>? actual) =>
        string.Equals(JsonSerializer.Serialize(expected ?? [], JsonOptions),
            JsonSerializer.Serialize(actual ?? [], JsonOptions), StringComparison.Ordinal);
}

public sealed class DisabledEvidenceSelectionExecutionPlan : IEvidenceSelectionExecutionPlan
{
    public EvidenceSelectionExecutionAuthorization Authorize(bool operatorIntent,
        EvaluatePolicyQuestionRequest request) => new(false, null, "NoOwnerApprovedExecutionPlanConfigured");

    public bool IsApprovedSyntheticDocument(string title, string jurisdiction, string planType,
        DateOnly? effectiveDate, DateOnly? expirationDate, string contentSha256) => false;
}

public static class C191LiveEvidenceSelectionConfiguration
{
    public const string ModelName = "qwen3:8b-q4_K_M";
    public const string ModelDigest = "500a1f067a9f782620b40bee6f7b0c89e17ae61f686b92c24933e4ca4b2b8b41";
    public const string PromptContractVersion = "hcp-policy-evidence-selection-v1";
    private static readonly Regex CommitPattern = new("^[a-f0-9]{40}$", RegexOptions.CultureInvariant);
    private static readonly Regex Sha256Pattern = new("^[a-f0-9]{64}$", RegexOptions.CultureInvariant);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static bool IsRemoteAddressAllowed(IPAddress? remoteAddress, bool liveProviderConfigured)
    {
        if (remoteAddress is null)
            return !liveProviderConfigured;
        if (remoteAddress.IsIPv4MappedToIPv6)
            remoteAddress = remoteAddress.MapToIPv4();
        return IPAddress.IsLoopback(remoteAddress);
    }

    public static C191LiveEvidenceSelectionHostOptions Load(IConfiguration configuration,
        IHostEnvironment environment, string contentRoot)
    {
        if (!environment.IsDevelopment() ||
            !configuration.GetValue<bool>("Hcp:ExperimentalEvidenceSelection:Enabled") ||
            !configuration.GetValue<bool>("Hcp:ExperimentalEvidenceSelection:LiveProviderEnabled") ||
            !configuration.GetValue<bool>("Hcp:ExperimentalEvidenceSelection:OwnerExecutionPlanOptIn"))
            throw new InvalidOperationException("Live evidence selection requires a Development host and explicit host-level opt-in.");

        var apiAddress = ReadLoopbackAddress(configuration, "ApiListenAddress");
        var webAddress = ReadLoopbackAddress(configuration, "WebAddress");
        var ollamaEndpoint = ReadLoopbackAddress(configuration, "OllamaEndpoint");
        if (apiAddress.Scheme != Uri.UriSchemeHttp || webAddress.Scheme != Uri.UriSchemeHttp ||
            ollamaEndpoint.AbsoluteUri != "http://127.0.0.1:11434/")
            throw new InvalidOperationException("C191 requires literal HTTP loopback API, Web, and approved Ollama addresses.");

        var configuredModel = configuration["Hcp:ExperimentalEvidenceSelection:ModelName"];
        var configuredDigest = configuration["Hcp:ExperimentalEvidenceSelection:ModelDigest"];
        if (!string.Equals(configuredModel, ModelName, StringComparison.Ordinal) ||
            !string.Equals(configuredDigest, ModelDigest, StringComparison.Ordinal))
            throw new InvalidOperationException("C191 permits only the approved local model identity and observed manifest digest.");

        var contentRootFull = Path.GetFullPath(contentRoot);
        var evidenceRoot = Path.GetFullPath(Path.Combine(contentRootFull, "results", "reviews",
            "CODEXPROMPT191-evidence")) + Path.DirectorySeparatorChar;
        var planPath = ResolveEvidencePath(contentRootFull, evidenceRoot,
            configuration["Hcp:ExperimentalEvidenceSelection:ExecutionPlanPath"], "execution-plan.json");
        var ledgerPath = ResolveEvidencePath(contentRootFull, evidenceRoot,
            configuration["Hcp:ExperimentalEvidenceSelection:LedgerPath"], "execution-ledger.json");
        if (string.Equals(planPath, ledgerPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The C191 plan and request ledger must use distinct files.");

        var planBytes = File.ReadAllBytes(planPath);
        var planSha = Convert.ToHexString(SHA256.HashData(planBytes)).ToLowerInvariant();
        var plan = JsonSerializer.Deserialize<C191ExecutionPlan>(planBytes, JsonOptions)
            ?? throw new InvalidOperationException("The C191 owner-approved execution plan is empty or invalid.");
        ValidatePlan(plan);

        var promptPath = Path.Combine(contentRootFull, "docs", "prompts", "CODEXPROMPT191.md");
        var promptSha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(promptPath))).ToLowerInvariant();
        if (!string.Equals(plan.AuthorizationPromptSha256, promptSha, StringComparison.Ordinal))
            throw new InvalidOperationException("The C191 plan is not bound to the approved authorization prompt bytes.");

        var sourceCommit = ResolveCommittedSource(contentRootFull);
        if (!string.Equals(plan.SourceCommit, sourceCommit, StringComparison.Ordinal))
            throw new InvalidOperationException("The owner-approved execution plan is bound to a different committed source revision.");
        if (File.Exists(ledgerPath) || File.Exists(ledgerPath + ".writing"))
            throw new InvalidOperationException("The exclusive C191 request ledger already exists; the run cannot be resumed or retried.");

        return new C191LiveEvidenceSelectionHostOptions(apiAddress, webAddress, ollamaEndpoint,
            planPath, ledgerPath, sourceCommit, planSha, plan);
    }

    private static Uri ReadLoopbackAddress(IConfiguration configuration, string name)
    {
        var value = configuration[$"Hcp:ExperimentalEvidenceSelection:{name}"];
        if (!Uri.TryCreate(value, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttp ||
            !IPAddress.TryParse(address.Host, out var ip) || !IPAddress.IsLoopback(ip) ||
            !string.IsNullOrEmpty(address.UserInfo) || address.AbsolutePath is not ("" or "/") ||
            !string.IsNullOrEmpty(address.Query) || !string.IsNullOrEmpty(address.Fragment))
            throw new InvalidOperationException($"C191 {name} must be an HTTP address using a literal loopback IP.");
        return new Uri(address.GetLeftPart(UriPartial.Authority) + "/", UriKind.Absolute);
    }

    private static string ResolveEvidencePath(string contentRoot, string evidenceRoot, string? configuredPath,
        string defaultName)
    {
        var path = string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(evidenceRoot, defaultName)
            : Path.IsPathRooted(configuredPath) ? Path.GetFullPath(configuredPath) :
                Path.GetFullPath(Path.Combine(contentRoot, configuredPath));
        if (!path.StartsWith(evidenceRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("C191 plan and ledger files must remain under the bounded review evidence directory.");
        return path;
    }

    private static void ValidatePlan(C191ExecutionPlan plan)
    {
        if (plan.Schema != "healthcarepolicycopilot.c191-execution-plan.v1" ||
            !Regex.IsMatch(plan.RunId, "^C191-[a-f0-9]{32}$", RegexOptions.CultureInvariant) ||
            !CommitPattern.IsMatch(plan.SourceCommit) || plan.AuthorizationReference != "CODEXPROMPT191" ||
            !Sha256Pattern.IsMatch(plan.AuthorizationPromptSha256) ||
            plan.ModelName != ModelName || plan.ConfiguredModelDigest != ModelDigest ||
            plan.ObservedManifestDigest != ModelDigest || plan.PromptContractVersion != PromptContractVersion ||
            plan.MaximumContextTokens != 4_096 || plan.MaximumOutputTokens != 256 ||
            plan.MaximumRequests != 5 || plan.MaximumRequestSeconds != 300 || plan.MaximumAggregateSeconds != 1_200 ||
            plan.Cases is null || plan.Cases.Count != 5 || plan.Cases.Any(item =>
                string.IsNullOrWhiteSpace(item.CaseId) || string.IsNullOrWhiteSpace(item.Question) ||
                string.IsNullOrWhiteSpace(item.Jurisdiction) || string.IsNullOrWhiteSpace(item.PlanType)) ||
            plan.Cases.Select(item => item.CaseId).Distinct(StringComparer.Ordinal).Count() != plan.Cases.Count ||
            plan.Documents is null || plan.Documents.Count == 0 || plan.Documents.Any(document =>
                string.IsNullOrWhiteSpace(document.Title) || string.IsNullOrWhiteSpace(document.Jurisdiction) ||
                string.IsNullOrWhiteSpace(document.PlanType) || !Sha256Pattern.IsMatch(document.ContentSha256)))
            throw new InvalidOperationException("The C191 plan does not match the owner-authorized scope, source, model, and bounds.");
    }

    private static string ResolveCommittedSource(string contentRoot)
    {
        var sourcePaths = new[]
        {
            "src", "tests", "HealthcarePolicyCopilot.sln", "Directory.Build.props",
            "Directory.Build.targets", "Directory.Packages.props", "global.json"
        };
        var statusArguments = new[] { "status", "--porcelain", "--" }.Concat(sourcePaths).ToArray();
        var diffArguments = new[] { "diff", "--quiet", "HEAD", "--" }.Concat(sourcePaths).ToArray();
        var stagedDiffArguments = new[] { "diff", "--cached", "--quiet", "HEAD", "--" }.Concat(sourcePaths).ToArray();
        if (RunGit(contentRoot, ["rev-parse", "HEAD"], out var output) != 0 ||
            !CommitPattern.IsMatch(output.Trim()))
            throw new InvalidOperationException("C191 requires a committed, identifiable source revision.");
        if (RunGit(contentRoot, statusArguments, out var status) != 0 || !string.IsNullOrWhiteSpace(status) ||
            RunGit(contentRoot, diffArguments, out _) != 0 ||
            RunGit(contentRoot, stagedDiffArguments, out _) != 0)
            throw new InvalidOperationException("The C191 source-bound execution plan requires a clean committed source tree.");
        return output.Trim();
    }

    private static int RunGit(string workingDirectory, IReadOnlyList<string> arguments, out string standardOutput)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("Git source identity could not be checked for the C191 execution plan.");
        standardOutput = process.StandardOutput.ReadToEnd();
        _ = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode;
    }
}
