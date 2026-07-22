# Healthcare Policy Copilot

Healthcare Policy Copilot is a .NET 8, HIPAA-aligned architecture MVP for grounded healthcare-policy Q&A and draft recommendations that always require a human decision. The current implementation is entirely local: documents, chunks, search results, answers, reviews, and audits live in memory and require no credentials or external services.

## Architecture

The API depends on application interfaces, domain records, and deterministic infrastructure adapters. Text ingestion normalizes `.txt` content and creates overlapping chunks. Lexical retrieval scores term frequency, unique matches, phrases, titles, and sections while applying jurisdiction, plan-type, effective-date, and expiration filters. A deterministic language-model simulator composes only retrieved sentences, validates citations, and refuses when relevance is insufficient.

```mermaid
sequenceDiagram
    participant Client
    participant API
    participant Chunker
    participant Repository
    participant Search as Search Service
    participant Model as Language Model Service
    participant Review as Review Service
    Client->>API: Upload policy
    API->>Chunker: Split document
    Chunker->>Repository: Store chunks
    Client->>API: Ask question
    API->>Search: Retrieve chunks
    Search->>Model: Grounded context
    Model->>API: Structured answer
    API->>Review: Create pending review when needed
    API->>Client: Answer, citations, usage, latency
```

### Web UI architecture

The .NET 8 Blazor Web App uses Interactive Server rendering and a strongly typed `HttpClient` API client. The browser never accesses Infrastructure directly; all document, question, review, trace, evaluation, dashboard, and system-status operations flow through safe API contracts. The API base URL is configured under `PolicyCopilotApi:BaseUrl` in the Web project settings.

```mermaid
flowchart LR
    Browser --> Blazor[Blazor Web]
    Blazor --> API[ASP.NET Core API]
    API --> Application[Application Services]
    Application --> Search[Local Search]
    Application --> Model[Deterministic Language Model]
    Application --> Review[Review Repository]
    Application --> Audit[Audit Repository]
    Application --> Trace[Trace Read Model]
```

## Build and run

```powershell
dotnet format HealthcarePolicyCopilot.sln
dotnet build HealthcarePolicyCopilot.sln
dotnet test HealthcarePolicyCopilot.sln
```

## Startup

1. Start the API first:

```powershell
dotnet run --project src/PolicyCopilot.Api --urls http://localhost:5080
```

1. Start the Web UI next:

```powershell
dotnet run --project src/PolicyCopilot.Web --urls http://localhost:5180
```

1. Open the Web UI in your browser:

- `http://localhost:5180/dashboard`

1. If you prefer Swagger for API exploration:

- `http://localhost:5080/swagger`

For the documented development configuration, run the API on `http://localhost:5143` and the Web UI on any available local port, then open `/dashboard`. Change `PolicyCopilotApi:BaseUrl` when the API uses a different address.

Open `http://localhost:5080/swagger`. Upload `samples/mri-medical-necessity-policy.txt` through `POST /api/documents` with title `MRI Medical Necessity Policy`, jurisdiction `GA`, and plan type `Commercial`. Then submit:

```json
{
  "question": "Does this policy require conservative treatment before an MRI can be authorized?",
  "userId": "demo-user",
  "correlationId": null,
  "jurisdiction": "GA",
  "planType": "Commercial"
}
```

Decision-oriented wording such as “Should this MRI authorization be approved?” creates a pending draft review. Only a caller identifying as `Reviewer` or `Administrator` may approve or reject it, and a decision cannot be changed.

## Web workflows

- **Upload:** open **Documents**, select one of the synthetic `.txt` files under `samples`, enter policy metadata, and upload. The success message preserves the correlation ID and links to trace navigation.
- **Question:** open **Ask Policy**, choose a sample or enter a question, then inspect the evidence badge, citations, missing information, usage, latency, and trace link.
- **Human review:** decision-oriented questions create a Pending draft. Open **Reviews**, provide reviewer identity and a supported role, confirm the human decision, and approve or reject it. Decisions are immutable.
- **AI traces:** **AI Traces** presents sanitized request, retrieval, model, validation, usage, latency, and audit panels without secrets or full uploaded documents.
- **Evaluations:** **Evaluations** runs synthetic deterministic cases individually or as a set and reports pass rate, evidence accuracy, citation accuracy, retrieval hit rate, latency, and estimated cost.

## Screenshots

> Placeholder: Dashboard overview

> Placeholder: Grounded answer with citations

> Placeholder: Human review decision

> Placeholder: AI trace pipeline

## Local deterministic RAG and limitations

Search is lexical rather than embedding-based, and answer construction is deterministic rather than generative. State disappears when the process stops. Only plain-text files up to 2 MB are supported; there is no PDF parsing, authentication, frontend, persistence, production PHI handling, or real model integration. Token and cost values are repeatable estimates, not provider billing.

A future Azure implementation can replace the interfaces with managed document storage, search, model, messaging, identity, monitoring, and durable audit adapters without changing the human-review guardrails.

The planned roadmap may introduce Azure Storage, Azure AI Search, Azure OpenAI, managed messaging, identity, and monitoring behind the existing interfaces. None of those Azure providers are implemented or required by the current UI.

## Target Role Alignment

The **Architecture & Capabilities** page at `/capabilities` maps this reference application to a senior Microsoft .NET architect role and labels every capability by its actual maturity.

| Area | Current maturity | Project evidence or target |
|---|---|---|
| .NET architecture | Operational | Clean Architecture boundaries, ASP.NET Core APIs, Blazor, dependency injection, typed contracts, OpenAPI, and automated tests |
| Azure architecture | Planned | Provider abstractions target Container Apps, Azure OpenAI, Azure AI Search, Blob Storage, Key Vault, and Application Insights |
| Generative AI | Local Simulation | Deterministic grounded-answer provider with structured responses, evidence refusal, model metadata, prompt versioning, usage, and cost estimates; Azure OpenAI is planned |
| Retrieval-augmented generation | Local Simulation | Upload, extraction, chunking, metadata filters, lexical ranking, grounded context, citation validation, and insufficient-evidence handling; embeddings and hybrid/vector search are planned |
| Semantic Kernel | Planned | Policy, eligibility, recommendation, and review plugins with structured tool invocation traces are planned and not active |
| Agentic workflows | Local Simulation | Controlled multi-stage policy analysis separates retrieval, evidence assessment, recommendation drafting, validation, risk detection, and human authority |
| Human review | Operational | Role-validated approval and rejection, reviewer identity and comments, immutable decisions, audits, and correlation IDs |
| Event-driven integration | Planned | Application messaging interfaces and local publishers exist; Azure Service Bus, Event Grid, and durable workers are not implemented |
| Observability | Local Simulation | Safe local AI traces include retrieval, model metadata, validation, latency, tokens, estimated cost, and audit events; OpenTelemetry/Application Insights export is planned |
| Evaluation | Local Simulation | Synthetic deterministic cases report pass rate, evidence accuracy, citation accuracy, retrieval hit rate, latency, and estimated cost |
| Infrastructure as code | Planned | Bicep modules and Azure environment parameters have not been implemented |
| CI/CD | Planned | GitHub Actions for build, test, container publishing, workload-identity authentication, deployment, and health verification have not been implemented |

The application intentionally runs without cloud credentials. Planned Azure providers can replace local adapters through configuration without moving final healthcare decision authority away from an authorized human reviewer.

## Safety and data disclaimer

This MVP is HIPAA-aligned architecture, not a claim of HIPAA compliance. It drafts recommendations but never makes final care approvals or denials. Consequential outcomes require explicit human review and reviewer identity capture. Use only the fictional, de-identified content under `samples`; never use patient information, production policy data, or secrets in local development.
