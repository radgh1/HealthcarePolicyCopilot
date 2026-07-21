# Healthcare Policy Copilot (MVP Foundation)

Healthcare Policy Copilot is a production-style, HIPAA-aligned architecture MVP for grounded policy Q&A and human-reviewed recommendations.

This first pass delivers a local, compile-ready foundation with clean architecture, in-memory/fake dependencies, initial API contracts, and focused unit tests.

## What is Implemented

- .NET 8 solution with clean architecture project layout.
- Core domain models for policy documents, chunks, questions, grounded answers, citations, and recommendations.
- Application interfaces for all external dependencies.
- Local fake/in-memory infrastructure adapters for storage, search, language model, messaging, audit, review, and cost calculation.
- First working RAG-like question workflow with evidence checks, citation requirements, refusal behavior, and timing/cost telemetry fields.
- Human-in-the-loop enforcement preventing AI-role approvals.
- Initial minimal API endpoints.
- Initial synthetic evaluation dataset and expected behavior artifacts.

## Repository Structure

- src/PolicyCopilot.Api
- src/PolicyCopilot.Web
- src/PolicyCopilot.Application
- src/PolicyCopilot.Domain
- src/PolicyCopilot.Infrastructure
- src/PolicyCopilot.Workers
- tests/PolicyCopilot.UnitTests
- tests/PolicyCopilot.IntegrationTests
- tests/PolicyCopilot.ArchitectureTests
- evals
- infrastructure/modules
- docs

## API Endpoints (Initial)

- POST /api/documents
- GET /api/documents
- POST /api/questions
- GET /api/questions/{id}
- GET /api/reviews
- GET /api/reviews/{id}
- POST /api/reviews/{id}/approve
- POST /api/reviews/{id}/reject
- GET /api/health

## Local Run

1. Build the solution:
   dotnet build
2. Run tests:
   dotnet test
3. Run the API:
   dotnet run --project src/PolicyCopilot.Api

Swagger UI is enabled in development mode.

## Security Notes

- No real Azure credentials are included.
- Azure services are abstracted behind interfaces.
- Local mode uses deterministic fake/in-memory implementations.
- The MVP must not be presented as HIPAA compliant; it is HIPAA-aligned architecture.

## Next Iteration Ideas

- Add persistent stores and production Azure adapters behind existing interfaces.
- Add richer authorization/authentication policies and role enforcement.
- Expand tests for idempotency, correlation propagation, and telemetry redaction behavior.
