using PolicyCopilot.Web.Models;

namespace PolicyCopilot.Web.Services;

public static class CapabilityCatalog
{
    public static IReadOnlyList<SystemCapability> Create(SystemStatus runtime)
    {
        var azureOpenAi = runtime.LastExecutionAiProvider.Contains("AzureOpenAI", StringComparison.OrdinalIgnoreCase);
        var azureSearch = runtime.SearchProvider.Contains("azure", StringComparison.OrdinalIgnoreCase);

        return
        [
            Capability("dotnet", "Design and build maintainable enterprise applications using C#, .NET and ASP.NET Core.",
                "Clean Architecture .NET application", "Layered application boundaries keep business workflows independent from delivery and provider concerns.",
                CapabilityStatus.Operational, [Link("View system status", "/system")],
                ["C#", ".NET 8", "ASP.NET Core", "Blazor", "OpenAPI"],
                ["ASP.NET Core API", "Blazor Web application", "Dependency injection", "Typed contracts", "Application and infrastructure separation", "Automated tests", "Swagger/OpenAPI"]),
            Capability("generative-ai", "Apply large language models to enterprise business workflows.",
                "Grounded healthcare-policy question answering", "Structured answers are grounded in retrieved policy text and refused when supporting evidence is inadequate.",
                azureOpenAi ? CapabilityStatus.Operational : CapabilityStatus.LocalSimulation, [Link("Ask a policy question", "/ask"), Link("Inspect AI traces", "/traces")],
                ["Azure OpenAI", "Structured Output", "Prompt Versioning", "Model Validation"],
                ["Structured AI responses", "Sufficient-evidence validation", "Evidence refusal", "Model metadata", "Prompt versioning", "Usage accounting", $"Configured AI provider: {runtime.ConfiguredAiProvider}", $"Last AI execution: {runtime.LastExecutionAiProvider}"]),
            Capability("rag", "Design and implement retrieval-augmented generation using embeddings, vector search and grounded source material.",
                "Policy-document RAG pipeline", "The active local pipeline demonstrates the RAG workflow with lexical ranking; embeddings, hybrid search and vector search remain Azure-provider targets.",
                azureSearch ? CapabilityStatus.Operational : CapabilityStatus.LocalSimulation, [Link("Manage policy documents", "/documents"), Link("Run grounded Q&A", "/ask")],
                ["RAG", "Embeddings", "Hybrid Search", "Vector Search", "Citations"],
                ["Document upload", "Text extraction", "Document chunking", "Metadata filtering", "Retrieval ranking", "Grounded context", "Source citations", "Insufficient-evidence handling", $"Active retrieval provider: {runtime.SearchProvider}"]),
            Capability("semantic-kernel", "Use Semantic Kernel or a similar framework for AI orchestration, tool calling and workflow composition.",
                "Policy analysis orchestration", "Planned orchestration will expose policy search, eligibility, recommendation and review plugins with structured tool results and invocation traces.",
                CapabilityStatus.Planned, [Link("View the current trace pipeline", "/traces")],
                ["Semantic Kernel", "Plugins", "Tool Calling", "Structured Workflows"],
                ["Policy search plugin (planned)", "Eligibility plugin (planned)", "Recommendation plugin (planned)", "Review plugin (planned)", "Tool invocation records (planned)", "Orchestration trace (planned)"]),
            Capability("agentic", "Design controlled agentic workflows that can reason over business information, invoke tools and complete multi-step tasks.",
                "Controlled policy-analysis workflow", "The deterministic workflow separates retrieval, evidence assessment, recommendation drafting, citation validation, risk detection and human review. AI cannot approve or reject its own recommendation.",
                CapabilityStatus.LocalSimulation, [Link("Inspect the controlled workflow", "/traces"), Link("Open human reviews", "/reviews")],
                ["Agentic Workflow", "Guardrails", "Tool Calling", "Human Oversight"],
                ["Retrieval", "Evidence assessment", "Recommendation drafting", "Citation validation", "Risk detection", "Human review", "Final decision reserved for an authorized reviewer"]),
            Capability("human-review", "Implement human approval, governance and audit controls for consequential AI outputs.",
                "Human review queue", "Decision-oriented answers create draft recommendations that remain pending until an authorized human records an immutable decision.",
                CapabilityStatus.Operational, [Link("Open the review queue", "/reviews")],
                ["Human Review", "Role Validation", "Audit Trail", "Correlation IDs"],
                ["Pending recommendations", "Reviewer roles", "Approval and rejection", "Reviewer comments", "Immutable decision status", "Audit records", "Correlation IDs"]),
            Capability("observability", "Make AI workflows observable, traceable and supportable in production.",
                "AI Trace Viewer", "Local trace records expose the complete deterministic pipeline. OpenTelemetry and Application Insights export remain planned Azure-provider work.",
                CapabilityStatus.LocalSimulation, [Link("Open AI Traces", "/traces")],
                ["OpenTelemetry", "Application Insights", "Distributed Tracing", "Cost Monitoring"],
                ["Request trace", "Retrieval results and ranking", "Filters", "Model and prompt metadata", "Citation validation", "Recommendation classification", "Latency", "Token usage", "Estimated cost", "Audit timeline", $"Active trace provider: {runtime.TraceProvider}"]),
            Capability("evaluation", "Measure AI quality rather than relying on subjective demonstrations.",
                "AI evaluation framework", "Synthetic deterministic cases report repeatable local metrics; production groundedness graders and provider-backed evaluations remain future work.",
                CapabilityStatus.LocalSimulation, [Link("Run evaluations", "/evaluations")],
                ["Evaluation", "Groundedness", "Retrieval Metrics", "Citation Accuracy"],
                ["Synthetic evaluation cases", "Expected answers and citations", "Sufficient-evidence accuracy", "Citation accuracy", "Retrieval hit rate", "Groundedness target", "Latency", "Cost", "Pass rate"]),
            Capability("events", "Build scalable and reliable event-driven integrations using Azure services.",
                "Asynchronous ingestion and review events", "The application defines messaging boundaries and local publishers. Azure Service Bus, Event Grid and durable workers are not implemented.",
                CapabilityStatus.Planned, [],
                ["Azure Service Bus", "Event Grid", "Worker Services", "Asynchronous Processing"],
                ["Document uploaded → Event Grid → ingestion worker → embeddings → Azure AI Search", "Question submitted → Service Bus → analysis worker → recommendation → review event", $"Active messaging provider: {runtime.MessagingProvider}", $"Active event provider: {runtime.EventProvider}"]),
            Capability("azure", "Design secure, scalable Azure-hosted application architectures.",
                "Azure-ready cloud architecture", "Provider interfaces permit progressive Azure adoption; the current runtime remains credential-free and local.",
                CapabilityStatus.Planned, [Link("Inspect active providers", "/system")],
                ["Azure", "Container Apps", "Managed Identity", "Key Vault", "Application Insights"],
                ["Target: Azure Container Apps", "Target: Azure OpenAI", "Target: Azure AI Search", "Target: Blob Storage", "Target: Service Bus and Event Grid", "Target: Key Vault and Application Insights", $"Active storage provider: {runtime.StorageProvider}"]),
            Capability("devops", "Automate build, testing, infrastructure provisioning and deployment.",
                "Automated Azure delivery pipeline", "Bicep modules and GitHub Actions deployment workflows are intentionally planned and are not represented as active.",
                CapabilityStatus.Planned, [],
                ["Bicep", "GitHub Actions", "CI/CD", "Workload Identity", "Container Registry"],
                ["Bicep modules (planned)", "Environment parameters (planned)", "Build and test automation (planned)", "Container build (planned)", "Workload identity (planned)", "Infrastructure and application deployment (planned)", "Health verification (planned)"]),
            Capability("security", "Design enterprise AI systems with appropriate security, privacy and governance controls.",
                "Security-conscious AI architecture", "HIPAA-aligned design considerations guide local safeguards. No formal compliance certification is claimed.",
                CapabilityStatus.LocalSimulation, [Link("View safe runtime diagnostics", "/system")],
                ["Managed Identity", "Least Privilege", "Safe Telemetry", "Data Minimization"],
                ["Managed identity design (planned)", "No source-controlled secrets", "Role validation", "Sanitized telemetry", "No full document content in audit events", "Citation constraints", "Human review", "Synthetic demonstration data"])
        ];
    }

    public static IReadOnlyList<ArchitectureDecision> Decisions =>
    [
        new("Provider abstraction", "The application separates business logic from AI and search providers. Local implementations support deterministic testing, while Azure implementations can be selected through configuration."),
        new("Grounding over unrestricted generation", "Answers must be based on retrieved policy evidence. Unsupported answers are refused, and sufficient answers require validated citations."),
        new("Human authority", "The AI may draft a recommendation, but it cannot approve or reject a healthcare coverage decision. Final authority remains with an authorized reviewer."),
        new("Observable AI", "Retrieval, model activity, validation, usage, latency, cost and review events are captured so the workflow can be inspected and evaluated."),
        new("Incremental Azure adoption", "The system operates locally without cloud credentials and can progressively replace local providers with Azure OpenAI, Azure AI Search and Azure messaging without rewriting the domain workflow.")
    ];

    public static IReadOnlyList<DemonstrationStep> Workflow =>
    [
        Step(1, "Upload a synthetic healthcare policy.", "Upload a policy", "/documents", true),
        Step(2, "Extract and divide the policy into searchable chunks.", "Inspect indexed chunks", "/documents", true),
        Step(3, "Ask a policy or coverage question.", "Ask Policy", "/ask", true),
        Step(4, "Retrieve the most relevant evidence.", "Inspect retrieval", "/traces", true),
        Step(5, "Generate a grounded answer using only retrieved evidence.", "View grounded Q&A", "/ask", true),
        Step(6, "Validate all citations.", "Inspect validation", "/traces", true),
        Step(7, "Identify missing information.", "View answer details", "/ask", true),
        Step(8, "Create a draft recommendation when the question requests a decision.", "Ask a decision question", "/ask", true),
        Step(9, "Require human approval or rejection.", "Open reviews", "/reviews", true),
        Step(10, "Record trace, latency, usage, estimated cost and audit events.", "Open AI Traces", "/traces", true),
        Step(11, "Run evaluation cases to measure quality.", "Run evaluations", "/evaluations", true),
        Step(12, "Deploy the same architecture to Azure through infrastructure as code.", null, null, false)
    ];

    private static SystemCapability Capability(string id, string job, string project, string description,
        CapabilityStatus status, IReadOnlyList<CapabilityLink> links, IReadOnlyList<string> technologies,
        IReadOnlyList<string> evidence) => new(id, job, project, description, status, links, technologies, evidence);
    private static CapabilityLink Link(string label, string route) => new(label, route);
    private static DemonstrationStep Step(int number, string description, string? label, string? route, bool implemented) =>
        new(number, description, label is null || route is null ? null : Link(label, route), implemented);
}
