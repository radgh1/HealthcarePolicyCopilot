using PolicyCopilot.Application.Models;
using PolicyCopilot.Infrastructure.SemanticKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace PolicyCopilot.UnitTests;

public sealed class C191EvidenceSelectionExecutionPlanTests
{
    [Fact]
    public void CallerIntentDoesNotAuthorizeAnUnlistedOrChangedQuestion()
    {
        var plan = CreatePlan();
        var approved = new EvaluatePolicyQuestionRequest(
            "Question about synthetic policy coverage?", "local-user", "corr-1", "State-A", "Plan-A")
        {
            ExperimentalExecutionCaseId = "CASE-1"
        };

        Assert.True(plan.Authorize(true, approved).Authorized);
        Assert.False(plan.Authorize(false, approved).Authorized);
        Assert.False(plan.Authorize(true, approved with { Question = "Changed question" }).Authorized);
        Assert.False(plan.Authorize(true, approved with { PlanType = "Other-Plan" }).Authorized);
        Assert.False(plan.Authorize(true, approved with { ExperimentalExecutionCaseId = "CASE-UNKNOWN" }).Authorized);
    }

    [Fact]
    public void SyntheticClassificationDoesNotAuthorizeAnUnlistedDocument()
    {
        var plan = CreatePlan();

        Assert.True(plan.IsApprovedSyntheticDocument("Synthetic Policy", "State-A", "Plan-A",
            new DateOnly(2026, 1, 1), null, new string('a', 64)));
        Assert.False(plan.IsApprovedSyntheticDocument("Synthetic Policy", "State-A", "Plan-A",
            new DateOnly(2026, 1, 1), null, new string('b', 64)));
        Assert.False(plan.IsApprovedSyntheticDocument("Unlisted Policy", "State-A", "Plan-A",
            new DateOnly(2026, 1, 1), null, new string('a', 64)));
    }

    [Fact]
    public void LiveRegistrationRequiresDevelopmentOptInAndLiteralLoopbackAddresses()
    {
        var disabled = new ConfigurationBuilder().AddInMemoryCollection().Build();
        Assert.Throws<InvalidOperationException>(() => C191LiveEvidenceSelectionConfiguration.Load(
            disabled, new TestHostEnvironment("Production"), Environment.CurrentDirectory));

        var nonLoopback = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Hcp:ExperimentalEvidenceSelection:Enabled"] = "true",
            ["Hcp:ExperimentalEvidenceSelection:LiveProviderEnabled"] = "true",
            ["Hcp:ExperimentalEvidenceSelection:OwnerExecutionPlanOptIn"] = "true",
            ["Hcp:ExperimentalEvidenceSelection:ApiListenAddress"] = "http://0.0.0.0:5154",
            ["Hcp:ExperimentalEvidenceSelection:WebAddress"] = "http://127.0.0.1:5174",
            ["Hcp:ExperimentalEvidenceSelection:OllamaEndpoint"] = "http://127.0.0.1:11434",
            ["Hcp:ExperimentalEvidenceSelection:ModelName"] = C191LiveEvidenceSelectionConfiguration.ModelName,
            ["Hcp:ExperimentalEvidenceSelection:ModelDigest"] = C191LiveEvidenceSelectionConfiguration.ModelDigest
        }).Build();
        var exception = Assert.Throws<InvalidOperationException>(() => C191LiveEvidenceSelectionConfiguration.Load(
            nonLoopback, new TestHostEnvironment("Development"), Environment.CurrentDirectory));
        Assert.Contains("literal loopback", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LiveProviderRejectsUnknownAndNonLoopbackPeers()
    {
        Assert.False(C191LiveEvidenceSelectionConfiguration.IsRemoteAddressAllowed(null, liveProviderConfigured: true));
        Assert.False(C191LiveEvidenceSelectionConfiguration.IsRemoteAddressAllowed(
            System.Net.IPAddress.Parse("192.0.2.10"), liveProviderConfigured: true));
        Assert.True(C191LiveEvidenceSelectionConfiguration.IsRemoteAddressAllowed(
            System.Net.IPAddress.Loopback, liveProviderConfigured: true));
        Assert.True(C191LiveEvidenceSelectionConfiguration.IsRemoteAddressAllowed(
            null, liveProviderConfigured: false));
    }

    private static C191EvidenceSelectionExecutionPlan CreatePlan() => new(new C191ExecutionPlan(
        "healthcarepolicycopilot.c191-execution-plan.v1",
        "C191-0123456789abcdef0123456789abcdef",
        new string('c', 40),
        "CODEXPROMPT191",
        new string('d', 64),
        C191LiveEvidenceSelectionConfiguration.ModelName,
        C191LiveEvidenceSelectionConfiguration.ModelDigest,
        C191LiveEvidenceSelectionConfiguration.ModelDigest,
        C191LiveEvidenceSelectionConfiguration.PromptContractVersion,
        4_096,
        256,
        5,
        300,
        1_200,
        [new C191ApprovedCase("CASE-1", "Question about synthetic policy coverage?", "State-A", "Plan-A", null)],
        [new C191ApprovedDocument("Synthetic Policy", "State-A", "Plan-A", new DateOnly(2026, 1, 1), null,
            new string('a', 64))]));

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "PolicyCopilot.UnitTests";
        public string ContentRootPath { get; set; } = Environment.CurrentDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
