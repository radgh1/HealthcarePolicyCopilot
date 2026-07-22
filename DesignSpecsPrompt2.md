Continue building the existing **Healthcare Policy Copilot** solution.

The solution already compiles and exposes these Swagger endpoints:

* GET `/`
* GET `/api/health`
* POST `/api/documents`
* GET `/api/documents`
* POST `/api/questions`
* GET `/api/questions/{id}`
* GET `/api/reviews`
* GET `/api/reviews/{id}`
* POST `/api/reviews/{id}/approve`
* POST `/api/reviews/{id}/reject`

The current goal is to implement a complete **local RAG workflow** using deterministic in-memory infrastructure. Do not add Azure resources, real LLM credentials, Semantic Kernel, Service Bus, Event Grid, or a frontend yet.

## Objective

Make the current API demonstrate this end-to-end workflow:

1. Upload a plain-text healthcare policy document.
2. Extract and normalize its text.
3. Split it into searchable chunks.
4. Store the document and chunks in memory.
5. Ask a policy question.
6. Retrieve the most relevant chunks.
7. Produce a grounded structured answer.
8. Include citations to the retrieved chunks.
9. Refuse to answer when evidence is insufficient.
10. Create a pending human-review record for consequential recommendations.
11. Record latency, token estimates, cost estimates, correlation IDs, and audit entries.

The application must run locally without external services or credentials.

## First inspect the repository

Before changing files:

1. Inspect the current solution and project structure.
2. Identify existing domain models, interfaces, services, endpoints, and tests.
3. Reuse existing types where appropriate.
4. Do not create duplicate models or interfaces.
5. Provide a concise implementation plan before editing.

## Document ingestion

Update `POST /api/documents` so that it:

1. Accepts `.txt` files for this phase.
2. Rejects unsupported file types.
3. Rejects empty files.
4. Enforces a configurable maximum file size.
5. Reads the content asynchronously.
6. Normalizes whitespace.
7. Creates and stores a `PolicyDocument`.
8. Splits the document into chunks.
9. Stores each `PolicyChunk`.
10. Returns the document ID, status, and number of chunks created.

Use a default maximum file size of 2 MB.

Do not implement PDF parsing yet.

## Chunking strategy

Create or complete `IDocumentChunker`.

Implement `SimpleDocumentChunker` using these rules:

* Split on paragraphs where possible.
* Target approximately 700 characters per chunk.
* Use approximately 100 characters of overlap.
* Do not produce empty chunks.
* Preserve chunk order.
* Store `ChunkIndex`.
* Carry document metadata into every chunk:

  * document ID
  * title
  * jurisdiction
  * plan type
  * effective date
  * expiration date

Chunk IDs must be stable within the ingestion operation.

## Local retrieval

Create or complete `IPolicySearchService`.

Implement `InMemoryPolicySearchService`.

Do not use embeddings yet.

Use deterministic lexical scoring based on:

* case-insensitive term frequency
* unique query-term matches
* phrase matches
* title matches
* section matches, when section metadata exists
* jurisdiction filtering
* plan-type filtering
* effective-date filtering

Exclude expired policy chunks based on `IClock.UtcNow`.

Search should return the top five matching chunks by default.

Create a typed result such as:

```csharp
public sealed record PolicySearchResult(
    PolicyChunk Chunk,
    double Score,
    IReadOnlyList<string> MatchedTerms);
```

Retrieval must be deterministic so tests remain stable.

## Local language-model simulation

Create or complete `ILanguageModelService`.

Implement `DeterministicGroundedLanguageModelService`.

This is not intended to imitate an actual model. It should enforce the application contract and make the workflow testable.

Behavior:

* Accept the user question and retrieved chunks.
* Return insufficient evidence when no chunk exceeds a configurable minimum relevance score.
* When evidence is sufficient:

  * construct a concise answer using sentences from the highest-ranked chunks
  * cite every chunk used
  * never add facts absent from the retrieved content
  * return structured output
  * identify missing information when the question asks for facts not found in the chunks
* Return deterministic fake token counts.
* Return a model name such as `local-deterministic-rag`.
* Return a model version such as `1.0`.
* Return a prompt version such as `grounded-answer-v1`.

Use the existing typed response model where possible.

Do not generate probabilistic or random responses.

## Question workflow

Update `POST /api/questions` so that it:

1. Validates the request.
2. Creates or propagates a correlation ID.
3. Records start time.
4. Searches relevant policy chunks.
5. Calls the deterministic language-model service.
6. Validates that all returned citation chunk IDs exist in the retrieval results.
7. Produces a `GroundedAnswer`.
8. Records:

   * retrieved chunk count
   * retrieval latency
   * model latency
   * total latency
   * input token estimate
   * output token estimate
   * estimated cost
   * model name
   * model version
   * prompt version
   * sufficient-evidence status
9. Saves the question and answer.
10. Creates an audit record.
11. Creates a pending review record only when a recommendation is produced.
12. Returns the answer and review ID when applicable.

## Evidence rules

Enforce these rules in application code:

* A grounded answer must contain at least one valid citation.
* A sufficient-evidence answer without citations is invalid.
* Citation IDs must refer to chunks returned by retrieval.
* If no evidence is sufficient, return a refusal such as:

```text
The indexed policy documents do not contain sufficient evidence to answer this question.
```

* Do not allow the model service to create or approve a review.
* Only the human-review service may approve or reject a recommendation.

## Recommendation behavior

Create a recommendation only when the user’s question asks for a decision, qualification, coverage determination, eligibility determination, approval, denial, or authorization recommendation.

Detect this using a simple deterministic intent classifier based on terms such as:

* approve
* deny
* authorization
* eligible
* eligibility
* covered
* coverage
* qualifies
* qualification
* recommendation
* medical necessity

A recommendation must contain:

* summary
* draft recommendation
* supporting citations
* missing information
* risk flags
* `ReviewStatus.Pending`

The recommendation must clearly state that it is a draft requiring human review.

## Human review

Verify that:

* AI services cannot approve or reject recommendations.
* Approval requires:

  * reviewer ID
  * reviewer role
  * timestamp
  * optional comments
* Rejection requires the same fields.
* An already decided review cannot be approved or rejected again.
* Review actions create immutable audit entries.
* Correlation IDs propagate into review actions.

Valid reviewer roles for now:

* Reviewer
* Administrator

Reject other roles.

## Cost calculator

Implement or complete `IUsageCostCalculator`.

Use configurable fake rates:

* input tokens: $0.00015 per 1,000 tokens
* output tokens: $0.00060 per 1,000 tokens

The purpose is to demonstrate usage accounting, not real provider pricing.

Round estimated cost to six decimal places.

## Audit trail

Create or complete an in-memory audit service.

Record:

* audit ID
* timestamp
* correlation ID
* action
* entity type
* entity ID
* actor ID
* actor role
* sanitized details

Create audit entries for:

* document uploaded
* document chunked
* question submitted
* retrieval completed
* grounded answer created
* insufficient evidence returned
* recommendation created
* recommendation approved
* recommendation rejected

Never log full uploaded documents or raw sensitive prompts in audit details.

## API response shape

Return a useful response from `POST /api/questions`, including:

```json
{
  "questionId": "guid",
  "answer": "Grounded answer or refusal",
  "sufficientEvidence": true,
  "confidence": "High",
  "citations": [
    {
      "documentId": "guid",
      "documentTitle": "MRI Medical Necessity Policy",
      "chunkId": "guid",
      "chunkIndex": 2,
      "quotedText": "Relevant policy text..."
    }
  ],
  "missingInformation": [],
  "reviewId": "guid-or-null",
  "model": {
    "name": "local-deterministic-rag",
    "version": "1.0",
    "promptVersion": "grounded-answer-v1"
  },
  "usage": {
    "inputTokens": 420,
    "outputTokens": 86,
    "estimatedCost": 0.000115
  },
  "latency": {
    "retrievalMilliseconds": 3,
    "modelMilliseconds": 2,
    "totalMilliseconds": 7
  },
  "correlationId": "guid"
}
```

Use the project’s existing response types if already defined.

## Sample policy data

Create a `samples` directory at the repository root.

Add at least three synthetic `.txt` healthcare policies:

1. `mri-medical-necessity-policy.txt`
2. `physical-therapy-coverage-policy.txt`
3. `specialty-medication-policy.txt`

Use entirely fictional and de-identified content.

Each document should contain:

* policy title
* effective date
* coverage criteria
* exclusion criteria
* required documentation
* review requirements

Add a README explaining that all content is synthetic and for demonstration only.

## Tests

Add or complete tests for:

1. Uploading a text document creates chunks.
2. Empty documents are rejected.
3. Unsupported file types are rejected.
4. Relevant questions return cited answers.
5. Unanswerable questions return insufficient evidence.
6. Expired documents are excluded.
7. Jurisdiction filtering works.
8. Plan-type filtering works.
9. Citation IDs must belong to retrieved chunks.
10. Decision-oriented questions create pending reviews.
11. Informational questions do not create reviews.
12. AI services cannot approve a review.
13. Valid reviewers can approve a pending review.
14. Invalid reviewer roles are rejected.
15. A decided review cannot be decided twice.
16. Correlation IDs propagate.
17. Estimated cost is recorded.
18. Audit entries do not contain full document contents.
19. Retrieval results are deterministic.
20. Duplicate document processing does not create duplicate chunks.

Prefer unit tests for domain and application logic and integration tests for HTTP endpoint behavior.

## Swagger improvements

Improve Swagger descriptions and examples for:

* document upload
* question submission
* review approval
* review rejection

Add useful endpoint summaries and response types.

Include an example question:

```json
{
  "question": "Does this policy require conservative treatment before an MRI can be authorized?",
  "userId": "demo-user",
  "correlationId": null,
  "jurisdiction": "GA",
  "planType": "Commercial"
}
```

## README

Update the root README with:

* project purpose
* architecture overview
* current local-only implementation
* instructions to build and run
* instructions to open Swagger
* sample upload and question workflow
* explanation of deterministic local RAG
* limitations
* planned Azure implementation
* HIPAA-aligned disclaimer
* synthetic-data disclaimer

Include a Mermaid sequence diagram:

```text
Client
  -> API: Upload policy
API
  -> Chunker: Split document
Chunker
  -> Repository: Store chunks

Client
  -> API: Ask question
API
  -> Search Service: Retrieve chunks
Search Service
  -> Language Model Service: Grounded context
Language Model Service
  -> API: Structured answer
API
  -> Review Service: Create pending review when needed
API
  -> Client: Answer, citations, usage, latency
```

## Completion requirements

After implementation:

1. Run `dotnet format`.
2. Run `dotnet build`.
3. Run `dotnet test`.
4. Fix all compilation errors, warnings, and test failures.
5. Start the API locally.
6. Confirm `/api/health` returns HTTP 200.
7. Confirm Swagger loads.
8. Test one sample document upload.
9. Test one answerable question.
10. Test one unanswerable question.
11. Test one decision-oriented question that creates a pending review.
12. Summarize the implementation and exact commands used.

Do not proceed to real Azure integrations in this task.
