Continue building the Healthcare Policy Copilot Blazor application.

The goal of this task is to make the user interface clearly explain how the application demonstrates the skills requested for a Senior Microsoft .NET Architect Consultant with an AI-forward focus.

Do not merely add marketing copy. Connect each capability to working or planned application functionality and clearly distinguish current, simulated, in-progress, and planned features.

## Job-requirement summary

The target role requires a senior consultant who can:

* Architect enterprise applications using C#, .NET and ASP.NET Core
* Design Azure-hosted systems
* Modernize Microsoft-based applications
* Build APIs, integrations and distributed services
* Implement event-driven architectures
* Apply generative AI to business workflows
* Build retrieval-augmented generation systems
* Use embeddings and vector search
* Create grounded answers with citations
* Implement Semantic Kernel or comparable orchestration
* Build agentic and tool-calling workflows
* Add human review and approval controls
* Implement AI observability and traceability
* Measure latency, token usage and cost
* Evaluate retrieval, groundedness and citation quality
* Design secure and governable enterprise AI systems
* Automate infrastructure and application deployment
* Communicate architecture and technical tradeoffs clearly

## Add an Architecture & Capabilities page

Create a new Blazor page:

```text
/capabilities
```

Add the navigation item:

```text
Architecture & Capabilities
```

This page should explain what the system demonstrates and how it maps to the target job requirements.

Use a polished enterprise layout rather than a long unstructured text page.

## Page introduction

Add a concise introduction similar to:

```text
Healthcare Policy Copilot is an enterprise AI reference application built with
.NET and Azure-ready architecture. It demonstrates grounded generative AI,
retrieval-augmented generation, human oversight, observability, evaluation,
event-driven processing and automated cloud deployment.
```

Add a clearly visible disclaimer:

```text
This application uses synthetic healthcare-policy content and is intended for
architecture demonstration and software evaluation only. It does not provide
medical advice or final coverage determinations.
```

## Capability maturity legend

Display a legend for capability status:

* Operational
* Local Simulation
* In Progress
* Planned

Use accessible, reusable status badges.

Do not represent planned features as operational.

The status must come from a typed application capability model rather than being scattered as hardcoded strings throughout the component.

Create a type similar to:

```csharp
public enum CapabilityStatus
{
    Operational,
    LocalSimulation,
    InProgress,
    Planned
}
```

Create a capability record similar to:

```csharp
public sealed record SystemCapability(
    string Id,
    string JobRequirement,
    string ProjectCapability,
    string Description,
    CapabilityStatus Status,
    string? Route,
    IReadOnlyList<string> Technologies,
    IReadOnlyList<string> Evidence);
```

Place the model in an appropriate shared or Web-layer location.

## Job requirement mapping

Create a responsive capability matrix containing the following mappings.

### .NET enterprise architecture

Job requirement:

```text
Design and build maintainable enterprise applications using C#, .NET and
ASP.NET Core.
```

Project capability:

```text
Clean Architecture .NET application
```

Evidence should include:

* ASP.NET Core API
* Blazor Web application
* dependency injection
* typed contracts
* application and infrastructure separation
* automated tests
* Swagger/OpenAPI

Technology badges:

* C#
* .NET 8
* ASP.NET Core
* Blazor
* OpenAPI

Link to System Status or a relevant architecture section.

### Generative AI integration

Job requirement:

```text
Apply large language models to enterprise business workflows.
```

Project capability:

```text
Grounded healthcare-policy question answering
```

Evidence should include:

* structured AI responses
* sufficient-evidence validation
* refusal when evidence is inadequate
* model metadata
* prompt versioning
* usage accounting

Technology badges:

* Azure OpenAI
* Structured Output
* Prompt Versioning
* Model Validation

Use the real provider status from the application.

When the local deterministic provider is active, show Local Simulation.

When Azure OpenAI is configured and active, show Operational.

### Retrieval-augmented generation

Job requirement:

```text
Design and implement retrieval-augmented generation using embeddings, vector
search and grounded source material.
```

Project capability:

```text
Policy-document RAG pipeline
```

Evidence should include:

* document upload
* text extraction
* document chunking
* metadata filtering
* retrieval ranking
* grounded context
* source citations
* insufficient-evidence handling

Technology badges:

* RAG
* Embeddings
* Hybrid Search
* Vector Search
* Citations

Link to:

```text
/documents
```

and:

```text
/ask
```

When in-memory lexical search is active, show Local Simulation.

When Azure AI Search hybrid retrieval is active, show Operational.

### Semantic Kernel orchestration

Job requirement:

```text
Use Semantic Kernel or a similar framework for AI orchestration, tool calling
and workflow composition.
```

Project capability:

```text
Policy analysis orchestration
```

Evidence should include, when implemented:

* policy search plugin
* eligibility plugin
* recommendation plugin
* review plugin
* tool invocation records
* orchestration trace
* structured tool results

Technology badges:

* Semantic Kernel
* Plugins
* Tool Calling
* Structured Workflows

Link to the AI Trace Viewer.

Show Planned or In Progress until the integration actually exists.

### Agentic workflows

Job requirement:

```text
Design controlled agentic workflows that can reason over business information,
invoke tools and complete multi-step tasks.
```

Project capability:

```text
Controlled policy-analysis workflow
```

Explain that the workflow separates:

* retrieval
* evidence assessment
* recommendation drafting
* citation validation
* risk detection
* human review
* final decision

Emphasize that the AI cannot approve or reject its own recommendation.

Technology badges:

* Agentic Workflow
* Guardrails
* Tool Calling
* Human Oversight

### Human-in-the-loop governance

Job requirement:

```text
Implement human approval, governance and audit controls for consequential AI
outputs.
```

Project capability:

```text
Human review queue
```

Evidence should include:

* pending recommendations
* reviewer roles
* approval
* rejection
* reviewer comments
* immutable decision status
* audit records
* correlation IDs

Technology badges:

* Human Review
* Role Validation
* Audit Trail
* Correlation IDs

Link to:

```text
/reviews
```

Mark Operational when the existing local review workflow functions.

### AI observability

Job requirement:

```text
Make AI workflows observable, traceable and supportable in production.
```

Project capability:

```text
AI Trace Viewer
```

Evidence should include:

* request trace
* retrieval results
* ranking scores
* filters
* model metadata
* prompt version
* citation validation
* recommendation classification
* latency
* token usage
* estimated cost
* audit timeline

Technology badges:

* OpenTelemetry
* Application Insights
* Distributed Tracing
* Cost Monitoring

Link to:

```text
/traces
```

Distinguish between local trace storage and Azure Application Insights telemetry.

### AI evaluation

Job requirement:

```text
Measure AI quality rather than relying on subjective demonstrations.
```

Project capability:

```text
AI evaluation framework
```

Evidence should include:

* synthetic evaluation cases
* expected answers
* expected citations
* sufficient-evidence accuracy
* citation accuracy
* retrieval hit rate
* groundedness
* latency
* cost
* pass rate

Technology badges:

* Evaluation
* Groundedness
* Retrieval Metrics
* Citation Accuracy

Link to:

```text
/evaluations
```

Use the actual implementation status.

### Event-driven Azure integration

Job requirement:

```text
Build scalable and reliable event-driven integrations using Azure services.
```

Project capability:

```text
Asynchronous ingestion and review events
```

Describe the intended flow:

```text
Document uploaded
    -> Event Grid
    -> Ingestion worker
    -> Embedding generation
    -> Azure AI Search indexing

Question submitted
    -> Service Bus
    -> Policy analysis worker
    -> Recommendation generated
    -> Review event published
```

Technology badges:

* Azure Service Bus
* Event Grid
* Worker Services
* Asynchronous Processing

Show Planned until actual Azure messaging is implemented.

### Azure cloud architecture

Job requirement:

```text
Design secure, scalable Azure-hosted application architectures.
```

Project capability:

```text
Azure-ready cloud architecture
```

Describe the target components:

* Azure Container Apps
* Azure OpenAI
* Azure AI Search
* Blob Storage
* Service Bus
* Event Grid
* Key Vault
* Application Insights
* managed identity

Technology badges:

* Azure
* Container Apps
* Managed Identity
* Key Vault
* Application Insights

Show the active providers from the system-status endpoint.

### DevOps and infrastructure as code

Job requirement:

```text
Automate build, testing, infrastructure provisioning and deployment.
```

Project capability:

```text
Automated Azure delivery pipeline
```

Evidence should include, when implemented:

* Bicep modules
* environment parameters
* GitHub Actions
* application build
* test execution
* container build
* Azure authentication using workload identity
* infrastructure deployment
* application deployment
* health verification

Technology badges:

* Bicep
* GitHub Actions
* CI/CD
* Workload Identity
* Container Registry

Show Planned until deployment files and workflows exist.

### Security and privacy

Job requirement:

```text
Design enterprise AI systems with appropriate security, privacy and
governance controls.
```

Project capability:

```text
Security-conscious AI architecture
```

Evidence should include:

* managed identity design
* no source-controlled secrets
* role validation
* sanitized telemetry
* no full document content in audit events
* citation constraints
* human review
* synthetic demonstration data

Technology badges:

* Managed Identity
* Least Privilege
* Safe Telemetry
* Data Minimization

Do not claim formal HIPAA compliance.

Use language such as:

```text
HIPAA-aligned design considerations
```

rather than:

```text
HIPAA compliant
```

## Architecture diagram

Add a visual architecture section.

Use Mermaid if the current UI supports Mermaid safely. Otherwise create an accessible HTML/CSS diagram.

Show:

```text
Blazor Web
    -> ASP.NET Core API
    -> Application Services

Application Services
    -> Document Ingestion
    -> Retrieval
    -> AI Orchestration
    -> Human Review
    -> Evaluation
    -> Audit and Trace

Azure target services:
    -> Azure OpenAI
    -> Azure AI Search
    -> Blob Storage
    -> Service Bus
    -> Event Grid
    -> Application Insights
    -> Key Vault
```

Clearly distinguish:

* current local implementation
* optional Azure provider implementation
* planned cloud infrastructure

Use visual labels or borders rather than implying all services are already running.

## Demonstration workflow section

Add a section titled:

```text
End-to-End Demonstration
```

Display this numbered workflow:

1. Upload a synthetic healthcare policy.
2. Extract and divide the policy into searchable chunks.
3. Ask a policy or coverage question.
4. Retrieve the most relevant evidence.
5. Generate a grounded answer using only retrieved evidence.
6. Validate all citations.
7. Identify missing information.
8. Create a draft recommendation when the question requests a decision.
9. Require human approval or rejection.
10. Record trace, latency, usage, estimated cost and audit events.
11. Run evaluation cases to measure quality.
12. Deploy the same architecture to Azure through infrastructure as code.

Each implemented step should link to its corresponding page.

## Interview talking-points section

Add a section titled:

```text
Architecture Decisions
```

Create concise cards explaining these decisions:

### Provider abstraction

```text
The application separates business logic from AI and search providers. Local
implementations support deterministic testing, while Azure implementations can
be selected through configuration.
```

### Grounding over unrestricted generation

```text
Answers must be based on retrieved policy evidence. Unsupported answers are
refused, and sufficient answers require validated citations.
```

### Human authority

```text
The AI may draft a recommendation, but it cannot approve or reject a healthcare
coverage decision. Final authority remains with an authorized reviewer.
```

### Observable AI

```text
Retrieval, model activity, validation, usage, latency, cost and review events
are captured so the workflow can be inspected and evaluated.
```

### Incremental Azure adoption

```text
The system operates locally without cloud credentials and can progressively
replace local providers with Azure OpenAI, Azure AI Search and Azure messaging
without rewriting the domain workflow.
```

## Current system panel

Use the existing system-status endpoint to display:

* AI provider
* retrieval provider
* messaging provider
* event provider
* storage provider
* trace provider
* application version
* environment

Add a heading:

```text
Current Runtime Configuration
```

Do not hardcode Azure as active when the local providers are being used.

## Portfolio summary

Add a concise portfolio summary suitable for a technical interviewer:

```text
This project demonstrates how a senior .NET architect can turn generative AI
into a controlled enterprise workflow. It combines a clean .NET architecture,
retrieval-augmented generation, citations, human approval, observability,
evaluation and an Azure-ready deployment model.
```

## Reusable components

Create reusable components where useful:

* `CapabilityStatusBadge`
* `TechnologyBadge`
* `CapabilityCard`
* `ArchitectureDecisionCard`
* `RequirementMappingTable`
* `DemonstrationWorkflow`
* `RuntimeConfigurationPanel`

Keep components small and typed.

## Responsive behavior

The page must work on:

* desktop
* tablet
* mobile

On smaller screens, transform wide comparison tables into stacked capability cards.

## Accessibility

Ensure:

* status is not communicated through color alone
* diagrams have text equivalents
* links have meaningful labels
* headings follow a logical hierarchy
* technology badges are readable
* interactive elements support keyboard navigation

## Testing

Add tests verifying:

1. The capabilities page renders all major target-role requirements.
2. Operational and planned statuses are visually distinct.
3. Planned capabilities are not presented as operational.
4. Runtime provider values come from system status.
5. RAG links point to Documents and Ask Policy.
6. Human-review capability links to Reviews.
7. Trace capability links to AI Traces.
8. Evaluation capability links to Evaluations.
9. The healthcare disclaimer is displayed.
10. The UI does not claim formal HIPAA compliance.
11. The page does not expose secrets or internal credentials.
12. The mobile layout remains readable.

## README update

Add a section titled:

```text
Target Role Alignment
```

Summarize how the project demonstrates:

* .NET architecture
* Azure architecture
* generative AI
* RAG
* Semantic Kernel
* agentic workflows
* human review
* event-driven integration
* observability
* evaluation
* infrastructure as code
* CI/CD

Clearly mark which capabilities are currently implemented and which are planned.

## Completion requirements

After implementation:

1. Run `dotnet format`.
2. Run `dotnet build`.
3. Run `dotnet test`.
4. Fix all errors, warnings and test failures.
5. Start the API and Blazor projects.
6. Open `/capabilities`.
7. Confirm that runtime provider statuses are accurate.
8. Confirm that implemented and planned capabilities are clearly distinguished.
9. Verify all page links.
10. Verify responsive behavior.
11. Summarize all files changed.
12. List any new API contracts or endpoints.
13. Do not implement the planned Azure services in this task.
