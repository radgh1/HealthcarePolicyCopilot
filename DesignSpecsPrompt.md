You are helping me build a production-style MVP called **Healthcare Policy Copilot**.

The system is a secure, event-driven .NET and Azure application that uses RAG, Semantic Kernel, human approval workflows, Azure Service Bus, Event Grid, Key Vault, Application Insights, and AI evaluation.

## Primary goal

Create the initial repository structure and working local MVP foundation.

The application should allow a user to:

1. Upload a de-identified healthcare policy document.
2. Store and index the document.
3. Ask a question about the policy.
4. Retrieve relevant document sections.
5. Generate a grounded answer with citations.
6. Produce a structured recommendation.
7. Require human approval before any consequential action.
8. Record latency, model usage, token usage, estimated cost, citations, and approval status.

Do not attempt to build the entire system in one pass. Start with the repository foundation, local abstractions, domain models, API contracts, and tests.

## Technology stack

Use:

* .NET 8
* C#
* ASP.NET Core Web API
* Blazor Web App for the initial UI
* Semantic Kernel
* Azure OpenAI behind an interface
* Azure AI Search behind an interface
* Azure Blob Storage behind an interface
* Azure Service Bus behind an interface
* Azure Event Grid behind an interface
* Azure Key Vault
* DefaultAzureCredential
* OpenTelemetry
* Application Insights
* FluentValidation
* xUnit
* Moq or NSubstitute
* FluentAssertions
* Bicep for Azure infrastructure

For local development, use in-memory or fake implementations so the solution can run without Azure credentials.

## Architecture

Use a clean architecture structure:

HealthcarePolicyCopilot/
src/
PolicyCopilot.Api/
PolicyCopilot.Web/
PolicyCopilot.Application/
PolicyCopilot.Domain/
PolicyCopilot.Infrastructure/
PolicyCopilot.Workers/
tests/
PolicyCopilot.UnitTests/
PolicyCopilot.IntegrationTests/
PolicyCopilot.ArchitectureTests/
evals/
infrastructure/
modules/
docs/
AGENTS.md
README.md
HealthcarePolicyCopilot.sln

Project responsibilities:

### PolicyCopilot.Domain

Contains:

* Entities
* Value objects
* Domain enums
* Domain events
* Domain exceptions
* No Azure SDK references
* No Semantic Kernel references
* No ASP.NET references

### PolicyCopilot.Application

Contains:

* Use cases
* Commands and queries
* Interfaces
* DTOs
* Validators
* Orchestration logic
* No direct Azure SDK usage

### PolicyCopilot.Infrastructure

Contains:

* Azure OpenAI implementation
* Azure AI Search implementation
* Blob Storage implementation
* Service Bus implementation
* Event Grid implementation
* Key Vault configuration
* Telemetry
* Fake and in-memory implementations for local development

### PolicyCopilot.Api

Contains:

* HTTP endpoints
* Authentication and authorization configuration
* Dependency injection
* Health checks
* OpenAPI
* Request validation
* Exception handling

### PolicyCopilot.Web

Contains:

* Document upload UI
* Policy-question UI
* Answer and citation display
* Human-review UI
* Telemetry summary display

### PolicyCopilot.Workers

Contains:

* Document ingestion worker
* Review workflow worker
* Service Bus message handlers

## Initial domain models

Create these domain models.

### PolicyDocument

Properties:

* Id
* FileName
* Title
* ContentType
* UploadedAt
* EffectiveDate
* ExpirationDate
* Status
* BlobUri
* Jurisdiction
* PlanType

### PolicyChunk

Properties:

* Id
* PolicyDocumentId
* Content
* Section
* PageNumber
* ChunkIndex
* EffectiveDate
* ExpirationDate
* Jurisdiction
* PlanType

### PolicyQuestion

Properties:

* Id
* Question
* SubmittedAt
* UserId
* CorrelationId

### Citation

Properties:

* PolicyDocumentId
* DocumentTitle
* Section
* PageNumber
* ChunkId
* QuotedText

### GroundedAnswer

Properties:

* QuestionId
* Answer
* Citations
* Confidence
* SufficientEvidence
* MissingInformation
* ModelName
* ModelVersion
* PromptVersion
* InputTokens
* OutputTokens
* EstimatedCost
* RetrievalLatencyMilliseconds
* ModelLatencyMilliseconds
* TotalLatencyMilliseconds

### AuthorizationRecommendation

Properties:

* Id
* QuestionId
* Summary
* Recommendation
* SupportingCitations
* MissingInformation
* RiskFlags
* ReviewStatus
* CreatedAt
* ReviewedAt
* ReviewerId
* ReviewerComments

### ReviewStatus

Values:

* Pending
* Approved
* Rejected
* NeedsChanges

## Application interfaces

Create these interfaces:

* IPolicyDocumentRepository
* IPolicyChunkRepository
* IDocumentStorage
* IDocumentTextExtractor
* IDocumentChunker
* IEmbeddingService
* IPolicySearchService
* ILanguageModelService
* IRecommendationService
* IHumanReviewService
* IMessagePublisher
* IEventPublisher
* IUsageCostCalculator
* IAuditService
* IClock

Every external dependency must be accessed through an interface.

## RAG behavior

Implement the first local RAG workflow using fake services.

The workflow should:

1. Validate the question.
2. Search policy chunks.
3. Return the top relevant chunks.
4. Refuse to fabricate an answer when evidence is insufficient.
5. Generate a grounded answer.
6. Require citations for every material claim.
7. Return missing-information fields when necessary.
8. Record retrieval and model timing.
9. Record fake token and cost data for now.

The language-model interface should return typed structured output rather than unstructured text.

Use a response model similar to:

```csharp
public sealed record GroundedModelResponse(
    string Answer,
    bool SufficientEvidence,
    string Confidence,
    IReadOnlyList<string> MissingInformation,
    IReadOnlyList<string> CitationChunkIds);
```

## Human-in-the-loop rule

The system may:

* Search policy documents.
* Summarize policies.
* Identify missing information.
* Draft recommendations.
* Prepare downstream messages.

The system must not:

* Approve or deny care.
* Send patient communications.
* Modify a clinical record.
* Publish a final authorization decision.

Those actions must require explicit human approval.

Enforce this rule in application logic, not only in prompts.

## Messaging patterns

Define these commands:

* IndexPolicyDocument
* EvaluatePolicyQuestion
* GenerateReviewPackage

Define these events:

* PolicyDocumentUploaded
* PolicyDocumentIndexed
* RecommendationCreated
* RecommendationApproved
* RecommendationRejected

Use Service Bus abstractions for commands.

Use Event Grid abstractions for events.

All message handlers must be idempotent and use correlation IDs.

## Security requirements

Follow these rules:

* Never store secrets in source code.
* Use DefaultAzureCredential.
* Support managed identity.
* Never log PHI or PII.
* Add a telemetry-redaction abstraction.
* Use synthetic or de-identified sample data only.
* Validate uploaded file type and file size.
* Reject executable files.
* Add role placeholders for User, Reviewer, and Administrator.
* Do not claim the MVP is HIPAA compliant.
* Describe it as HIPAA-aligned architecture.
* Record all review actions in an audit log.

## Observability

Add OpenTelemetry instrumentation for:

* HTTP requests
* Retrieval calls
* Language-model calls
* Message publication
* Message handling
* Human-review actions

Create a shared telemetry record containing:

* CorrelationId
* TraceId
* ModelName
* ModelVersion
* PromptVersion
* InputTokens
* OutputTokens
* EstimatedCost
* RetrievedChunkCount
* RetrievalLatencyMilliseconds
* ModelLatencyMilliseconds
* TotalLatencyMilliseconds
* HumanReviewRequired

## Evaluation

Create an `evals` directory containing:

* `dataset.jsonl`
* `README.md`
* `expected-results.json`

Include at least 10 synthetic evaluation questions:

* Direct answer questions
* Multi-document questions
* No-answer questions
* Expired-policy questions
* Conflicting-policy questions
* Misleading-assumption questions

Define planned metrics:

* Recall@5
* Citation correctness
* Groundedness
* Relevance
* No-answer accuracy
* Latency
* Cost per request

Do not fabricate metric results.

## Coding standards

* Enable nullable reference types.
* Treat warnings as errors.
* Use async APIs throughout.
* Pass CancellationToken to external calls.
* Use records for immutable DTOs.
* Prefer dependency injection.
* Avoid static service locators.
* Avoid business logic in controllers.
* Avoid large classes.
* Add XML documentation only where useful.
* Use structured logging.
* Never log raw prompts containing sensitive data.
* Validate all model responses.
* Use JSON schema or typed deserialization.
* Use deterministic fake implementations for tests.

## Tests

Create tests for:

1. A grounded answer includes at least one citation.
2. Insufficient evidence returns a refusal.
3. A recommendation cannot be approved by an AI service.
4. Human approval records reviewer identity and timestamp.
5. Expired policy chunks are excluded.
6. Jurisdiction filtering works.
7. Duplicate messages do not create duplicate records.
8. Cost calculation is recorded.
9. Correlation IDs propagate.
10. Sensitive text is redacted from telemetry.

## Initial API endpoints

Create:

* POST `/api/documents`
* GET `/api/documents`
* POST `/api/questions`
* GET `/api/questions/{id}`
* GET `/api/reviews`
* GET `/api/reviews/{id}`
* POST `/api/reviews/{id}/approve`
* POST `/api/reviews/{id}/reject`
* GET `/api/health`

Use minimal APIs or controllers consistently. Prefer minimal APIs if they remain organized.

## First implementation task

Perform only the following in the first pass:

1. Create the solution and project structure.
2. Add project references.
3. Add the core domain models.
4. Add application interfaces.
5. Add fake in-memory infrastructure implementations.
6. Add a working question-and-answer use case.
7. Add the initial API endpoints.
8. Add unit tests for grounded answers, insufficient evidence, and human approval.
9. Add `AGENTS.md`.
10. Add a clear `README.md`.
11. Make the solution compile.
12. Run all tests.

Before editing files, provide a concise implementation plan.

After implementation:

* Run `dotnet build`.
* Run `dotnet test`.
* Fix all failures.
* Summarize the files created.
* Explain how to run the API locally.
* Do not add real Azure credentials.
* Do not implement Azure deployments yet.
