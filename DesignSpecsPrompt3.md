Continue the existing Healthcare Policy Copilot solution.

The ASP.NET Core API and Swagger endpoints already work. The current application includes a local deterministic RAG workflow, document ingestion, chunking, retrieval, grounded answers, citations, review records, audit records, latency tracking, and estimated usage cost.

The next objective is to build a polished Blazor user interface that exposes the existing functionality. Do not implement Azure OpenAI, Azure AI Search, Semantic Kernel, Service Bus, Event Grid, Bicep, or GitHub Actions in this task.

## First inspect the solution

Before editing:

1. Inspect the existing solution structure.
2. Determine whether a Blazor project already exists.
3. Inspect all API request and response models.
4. Inspect the existing endpoints and Swagger contracts.
5. Reuse shared contracts where practical.
6. Do not duplicate domain models.
7. Provide a concise implementation plan before changing files.

## Application architecture

Create or complete:

```text
src/PolicyCopilot.Web
```

Use:

* .NET 8
* Blazor Web App
* Interactive Server rendering
* HttpClient for API communication
* Existing API contracts where practical
* Dependency injection
* Strongly typed API client services
* CancellationToken support
* Responsive layout

The web project must not directly reference Infrastructure.

It may reference a shared Contracts project if one already exists.

If API and Web run separately during development, configure the API base URL through configuration.

Example:

```json
{
  "PolicyCopilotApi": {
    "BaseUrl": "http://localhost:5143"
  }
}
```

Do not hardcode the API URL inside components.

## Navigation

Create a left navigation menu containing:

* Dashboard
* Documents
* Ask Policy
* Reviews
* AI Traces
* Evaluations
* System Status

Use a professional enterprise design.

Do not create a flashy consumer-style interface.

## Dashboard page

Create `/dashboard`.

Display cards for:

* total documents
* total chunks
* total questions
* pending reviews
* approved reviews
* rejected reviews
* average total latency
* estimated total cost

Display:

* recent questions
* recent document uploads
* pending reviews requiring attention
* current AI/search provider status

If the API does not yet expose a dashboard-summary endpoint, create a narrowly scoped API endpoint and application query for it.

Do not calculate dashboard totals by loading unlimited records into the browser.

## Documents page

Create `/documents`.

Display a table with:

* title
* jurisdiction
* plan type
* status
* chunk count
* effective date
* expiration date
* upload time

Include:

* loading state
* empty state
* error state
* refresh button
* document upload form

The upload form must support:

* `.txt` files
* title
* jurisdiction
* plan type
* effective date
* expiration date

Display validation messages.

After a successful upload:

* show a success notification
* refresh the document list
* show document ID
* show chunk count
* show status
* preserve correlation ID for trace navigation

Create `/documents/{id}`.

Display:

* document metadata
* processing status
* chunk count
* individual chunks
* chunk index
* section
* content preview
* ingestion audit events

If required endpoints do not exist, add read-only API endpoints using the current application architecture.

Do not expose full infrastructure objects.

## Ask Policy page

Create `/ask`.

Provide a form with:

* question
* user ID
* jurisdiction
* plan type
* correlation ID, generated automatically unless supplied

Include a sample-question selector based on the synthetic policy documents.

On submission:

* disable the submit button
* show a processing indicator
* call `POST /api/questions`
* display validation or API errors clearly

Display the resulting answer using distinct sections:

### Answer

Show:

* grounded answer text
* sufficient-evidence badge
* confidence badge
* draft-recommendation warning when applicable

### Citations

Display each citation as an expandable card with:

* document title
* chunk index
* section
* page number when available
* quoted text
* document ID
* chunk ID

### Missing information

Display missing-information items when present.

### Human review

When a review was created:

* show review ID
* show Pending status
* link to the review detail page
* clearly state that the AI output is not a final authorization or denial

### Usage

Display:

* provider
* model name
* model version
* prompt version
* input token estimate
* output token estimate
* estimated cost

### Latency

Display:

* retrieval milliseconds
* model milliseconds
* total milliseconds

### Trace

Provide a link to:

```text
/traces/{questionId}
```

Do not render raw JSON as the primary interface.

A collapsible raw-response panel may be included for developers.

## Question details

Create `/questions/{id}`.

Display:

* question
* answer
* metadata filters
* evidence status
* confidence
* citations
* missing information
* recommendation
* review status
* usage
* latency
* correlation ID
* audit timeline

## Reviews page

Create `/reviews`.

Display tabs or filters for:

* Pending
* Approved
* Rejected
* All

Display:

* question summary
* draft recommendation
* status
* created time
* correlation ID
* risk flags
* missing-information count

Create `/reviews/{id}`.

Show:

* original question
* grounded answer
* draft recommendation
* supporting citations
* missing information
* risk flags
* review history
* audit events

For pending reviews, provide:

* reviewer ID
* reviewer role
* comments
* Approve button
* Reject button

Supported roles:

* Reviewer
* Administrator

Require confirmation before submitting a decision.

After a decision:

* disable further decision controls
* show reviewer
* show timestamp
* show comments
* show immutable status

## AI Trace Viewer

Create `/traces` and `/traces/{questionId}`.

The trace list should display:

* question summary
* correlation ID
* timestamp
* sufficient-evidence result
* retrieval result count
* model/provider
* total latency
* estimated cost
* review status

The trace detail page should display an ordered pipeline:

```text
1. Request received
2. Validation completed
3. Retrieval started
4. Retrieval completed
5. Context assembled
6. Language-model call started
7. Language-model call completed
8. Answer validated
9. Recommendation classified
10. Review created, when applicable
11. Response returned
```

Use separate panels or tabs for:

### Request

* user ID
* jurisdiction
* plan type
* correlation ID
* question length

### Retrieval

* provider
* result count
* top-K
* retrieval latency
* result rank
* score
* matched terms
* chunk ID
* document title
* section
* content preview

### Model

* provider
* model
* version
* prompt version
* input tokens
* output tokens
* model latency

### Validation

* sufficient evidence
* citation validation
* invalid citations rejected
* recommendation intent detected
* missing information

### Usage

* token counts
* estimated cost
* total latency

### Audit

* timestamp
* action
* entity type
* entity ID
* sanitized details

Do not expose:

* secrets
* API keys
* connection strings
* raw Azure credentials
* sensitive full prompts
* full uploaded documents

If current models do not retain enough trace information, add typed trace records to the Application layer and store them through an interface such as:

```csharp
IAiTraceRepository
```

Implement an in-memory repository for now.

Do not leak provider SDK types into Domain, Application, API, or Web.

## Evaluations page

Create `/evaluations`.

For this task, provide a useful shell and local deterministic evaluation runner.

Allow the user to:

* view existing evaluation cases
* run all evaluations
* run one evaluation case
* inspect expected answer
* inspect actual answer
* inspect expected citations
* inspect actual citations
* see pass/fail

Display aggregate metrics:

* total cases
* passed cases
* pass rate
* sufficient-evidence accuracy
* citation accuracy
* retrieval hit rate
* average latency
* average estimated cost

Use existing sample policies and synthetic questions.

If no evaluation contracts exist, create a small application-level framework without adding external AI evaluation packages.

## System Status page

Create `/system`.

Display safe diagnostic information:

* application version
* environment
* API health
* AI provider
* search provider
* storage provider
* messaging provider
* event provider
* application start time
* current UTC time
* document count
* question count
* pending review count

Do not display secrets, full resource URLs, keys, or connection strings.

Create a safe API endpoint such as:

```text
GET /api/system/status
```

when necessary.

## API client

Create typed client abstractions such as:

```text
IPolicyCopilotApiClient
PolicyCopilotApiClient
```

Provide methods for:

* health
* dashboard summary
* document upload
* document listing
* document details
* ask question
* question details
* review listing
* review details
* approve review
* reject review
* trace listing
* trace details
* evaluation listing
* running evaluations
* system status

Handle:

* non-success status codes
* validation problem details
* timeouts
* cancellation
* network failures
* deserialization failures

Return application-friendly result objects rather than throwing unhandled exceptions into components.

## User experience

Every page must include:

* loading state
* empty state
* error state
* success feedback where appropriate
* disabled actions during submission
* readable timestamps
* responsive layout
* accessible labels
* keyboard-accessible controls

Use reusable components for:

* status badges
* citation cards
* loading indicators
* error alerts
* empty states
* correlation-ID display
* usage summary
* latency summary
* audit timeline

Avoid excessive animation.

## Styling

Use the existing design system if present.

Otherwise create a clean enterprise visual style using standard Blazor CSS.

The application should resemble a credible internal healthcare-policy operations tool.

Use:

* restrained spacing
* readable typography
* clear visual hierarchy
* cards and tables
* consistent badge styles
* warning panels for draft AI recommendations
* clear distinction between evidence, answer, and recommendation

Do not add a large frontend framework unless already present.

## Development launch

Configure the solution so developers can run both API and Web.

Provide documented commands such as:

```bash
dotnet run --project src/PolicyCopilot.Api
dotnet run --project src/PolicyCopilot.Web
```

Optionally add a solution launch profile or development orchestration project if this can be done simply.

Do not introduce .NET Aspire unless the repository already uses it.

## Tests

Add tests for:

1. API client handles successful document listing.
2. API client handles validation errors.
3. API client handles network failure.
4. Ask page displays a grounded answer.
5. Ask page displays insufficient evidence.
6. Ask page displays citations.
7. Ask page links to the created review.
8. Review approval requires valid reviewer information.
9. Decided reviews cannot be decided again.
10. Trace page displays retrieval results.
11. Trace page displays usage and latency.
12. System status omits secret values.
13. Evaluation summary calculates pass rate correctly.
14. Components display loading, empty, and error states.

Use bUnit if it is already present or add an appropriate stable version compatible with .NET 8.

Do not require a live Azure environment for tests.

## README

Update the README with:

* Web UI architecture
* how to run the API
* how to run the Blazor UI
* development URLs
* upload workflow
* question workflow
* review workflow
* trace-viewer explanation
* evaluation-page explanation
* screenshots section with placeholders
* current local provider limitations
* planned Azure provider roadmap

Include a Mermaid diagram showing:

```text
Browser
  -> Blazor Web
  -> ASP.NET Core API
  -> Application Services
  -> Local Search
  -> Deterministic Language Model
  -> Review Repository
  -> Audit Repository
  -> Trace Repository
```

## Completion requirements

After implementation:

1. Run `dotnet format`.
2. Run `dotnet build`.
3. Run `dotnet test`.
4. Fix build errors, warnings, and test failures.
5. Start the API.
6. Start the Blazor Web application.
7. Verify the Dashboard loads.
8. Upload a sample policy through the UI.
9. Ask an answerable question through the UI.
10. Verify citations display.
11. Ask an unanswerable question.
12. Verify insufficient evidence displays.
13. Ask a decision-oriented question.
14. Verify a pending review appears.
15. Approve or reject the review through the UI.
16. Open the AI Trace Viewer.
17. Verify retrieval, model, validation, usage, and audit details display.
18. Summarize all files changed.
19. List any API endpoints added.
20. Do not implement Azure integrations in this task.
