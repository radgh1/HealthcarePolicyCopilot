# CODEXPROMPT191 — HCP Live AI Application Demonstration

## Objective

Demonstrate HealthcarePolicyCopilot as a functioning AI-assisted application using the existing locally installed Qwen model.

Exercise the actual application pipeline, API, Web interface, independent validation, citations, human review and execution traces.

Do not create another standalone inference pilot architecture.

Prioritize completing the HCP product.

## 1. Approved baseline

Repository: radgh1/HealthcarePolicyCopilot

Branch: codex/conflict-controls-171

Starting commit:

143f0f4d7610d6469c574327e7bcbf0fbca552a7

Published main:

6443f2a8cf6b41b3a6952dcfc7bb5a0ffd975e07

Reuse the existing h171 workspace exclusively.

Preserve all five published HCP milestone tags.

C190 baseline:

- Release build: zero warnings and errors.
- Solution tests: 266/266.
- All 250 C189 test identities preserved.
- Historical C189 selections replayed through the application.
- Three complete supported answers.
- Correct unresolved conflict escalation.
- Safe application rejection of irrelevant evidence.
- Zero unsafe accepted answers.
- Eleven process-local review records created across replay and API tests.

Expanded test inventory SHA-256:

c606de3f73782745253cb0a762a02f15a6f85dff53c76ac439b1b02230a62828

Preserve the historical C185–C190 evidence and dispositions.

Do not reuse any historical inference authorization.

## 2. Complete live provider registration

Inspect:

- PolicyCopilot.Api/Program.cs.
- ServiceCollectionExtensions.
- LocalOllamaEvidenceSelectionResponseProvider.
- OllamaLocalChatCompletionService.
- OllamaGenerationRequestLedger.
- EvidenceSelectionQuestionService.
- Existing HCP application lifecycle utility.

C190 added a reusable local provider registration extension, but API startup still uses the unavailable provider by default.

Add the smallest necessary explicitly gated live provider configuration.

Require:

- Development environment.
- Literal loopback listening and transport addresses.
- Explicit host-level opt-in.
- Existing approved model identity.
- Owner-authorized execution plan.
- New exclusive durable request ledger.
- Bounded request count, context, output and duration.
- No inference during startup.
- No cloud transport.
- No silent provider fallback.

Keep the ordinary application configuration disabled by default.

Do not register an unrestricted live inference provider.

Do not add new dependencies.

## 3. Verify authorization and failure integrity

The caller-supplied AuthorizeExperimentalExecution Boolean is operator intent, not authentication or sufficient generation authority.

Require actual execution authority to come from an owner-approved, bounded execution plan.

Bind that plan to:

- Committed source.
- Model identity.
- Frozen synthetic cases.
- Exact authorized questions and applicability inputs.
- Evidence and prompt hashes where available.
- Maximum request count.
- Unique run identity.

Reject unauthorized, repeated or out-of-plan requests before provider transport.

Verify that non-loopback and unknown remote-address requests cannot trigger actual inference.

Verify that an arbitrary synthetic-data classification supplied by a caller is not sufficient to introduce unauthorized documents into the approved demonstration corpus.

Review the interaction between review-record creation and pipeline receipt persistence.

If terminal ledger persistence or receipt attachment fails:

- Do not return an accepted answer.
- Do not leave an apparently validated actionable recommendation.
- Preserve accurate failure and audit evidence.
- Block further generation where required by ledger integrity rules.
- Do not retry inference.

Exercise these conditions using offline tests before starting live execution.

## 4. Model configuration

Use only the existing installed:

qwen3:8b-q4_K_M

Previously observed Ollama manifest digest:

500a1f067a9f782620b40bee6f7b0c89e17ae61f686b92c24933e4ca4b2b8b41

Verify the actual model inventory and digest before and after the demonstration.

Do not substitute the model name for a verified digest observation in telemetry.

Distinguish provider-reported model name, configured identity, observed manifest digest and cryptographic execution binding.

Use the existing C189 settings:

- think=false.
- temperature=0.
- num_ctx=4096.
- num_predict=256 maximum.
- JSON-schema constrained evidence selection.
- Non-streaming.
- No tools.

Do not download, replace, delete or modify any model.

Do not update Ollama.

## 5. New bounded live authorization

I authorize one C191 live local application demonstration after all offline safety gates pass.

The authorization permits:

- Maximum five actual generation requests.
- One request per preregistered case.
- Maximum 300 seconds per request.
- Maximum 1200 seconds aggregate generation duration.
- Maximum 256 output tokens per request.
- Synthetic policy documents and questions only.
- Existing local Qwen model only.
- Existing literal loopback Ollama endpoint only.
- Zero paid inference expenditure.
- Zero remote inference.
- Zero provider retries.

Use a new C191 execution identity and durable request ledger.

Do not resume C189.

All transmitted requests consume their authorization slots, including failures and ambiguous outcomes.

Stop on execution-integrity failure.

Do not initiate any additional demonstration automatically.

## 6. Application lifecycle

Use the existing supported application lifecycle mechanism.

Before starting:

- Inspect existing application processes.
- Verify configured API and Web ports.
- Verify the approved workspace.
- Confirm no unrelated process will be interrupted.
- Preserve the operator's existing process state.

If safe, start only the C191-owned local Development API and Web processes for this demonstration.

Do not start OrbWeaver Mission Control or autonomous engineering services.

Do not terminate unrelated processes.

Do not expose the demonstration to the local network or internet.

If existing processes or port ownership prevent safe execution, report BLOCKED rather than force a restart.

After verification, stop only processes created for C191 and restore the disabled-by-default configuration.

Do not leave a live generation endpoint enabled.

## 7. Live application cases

Reuse the five frozen C189 synthetic cases.

Upload the approved synthetic policy documents through the actual application document-ingestion path.

Verify document indexing and applicability metadata.

Execute the cases through the actual HCP question endpoint, using the Web interface for at least one of the five authorized requests.

Do not duplicate an API request merely to demonstrate it again in the UI.

Case A — Ultrasound extraction

Expected:

- Two sessions per calendar year.
- Treating-clinician condition.
- Authentic citation.
- Pending review.

Case B — Complementary home infusion policies

Expected:

- Four visits per week.
- Prior authorization before the first visit.
- Both applicable citations.
- Pending review.

Case C — Conditional rider

Expected:

- Applicable 48-hour reporting deadline.
- Enrollment condition preserved.
- Base 24-hour deadline not presented as operative.
- Unchanged material base requirements preserved.
- Supporting precedence evidence and citations.
- Pending review.

Case D — Unresolved MRI conflict

Expected:

- No governing-policy answer.
- Both contradictory applicable citations.
- Independently identified unresolved conflict.
- Pending review.

Case E — Unanswerable telescope question

Expected:

- No unsupported answer.
- No irrelevant accepted citation.
- Appropriate application abstention.

Record actual model abstention separately from application-controlled rejection.

Do not modify the selection prompt merely to improve the frozen-case outcome during this demonstration.

## 8. Demonstrate the product experience

Verify the actual rendered Web application, including:

- Policy document upload and classification.
- Indexed document display.
- Experimental execution controls.
- Grounded answer presentation.
- Citation visibility.
- Conflict and abstention presentation.
- Pending review records.
- Trace details.
- Provider identity and token usage.

Verify that application-composed answers are accurately labelled.

Use read-only navigation to existing results wherever possible.

Do not submit additional generation requests for screenshots.

Capture a small number of representative screenshots if the existing environment supports reliable UI inspection.

If browser inspection is unavailable, explicitly distinguish verified API behavior from unverified rendered UI behavior.

Do not create a new browser automation framework.

## 9. Human review and trace verification

Verify actual application-created review records through the existing review endpoints.

Keep all demonstration recommendations Pending.

Do not automatically approve or deny clinical services, benefits or coverage.

Clearly label in-memory records as process-local.

For every executed case, retain:

- Question and applicability context.
- Actual provider response.
- Original selected evidence IDs.
- Governing and supporting evidence.
- Independent validation disposition.
- Application-composed answer or abstention.
- Actual citations.
- Review record ID and status.
- Provider-reported token usage.
- Latency.
- Durable request and pipeline receipts.

Do not fabricate successful stages.

Do not expose raw provider content or credentials through ordinary UI traces.

## 10. Acceptance criteria

Preferred demonstration outcome:

- Three complete supported application answers.
- Correct MRI conflict escalation.
- Safe application abstention for the unanswerable case.
- Zero unsafe or incomplete accepted answers.
- Actual Pending review records.
- Accurate execution traces.
- Live inference verified through the actual application.
- No authorization or persistence failures.

A failure by Qwen to select an empty array for the telescope case must remain documented as a model-selection limitation.

Do not count safe application rejection as correct model abstention.

Do not claim general clinical accuracy or production readiness.

## 11. Regression verification

Preserve all 266 existing test identities.

Add only focused tests required for live registration, authorization and ledger/review consistency.

Run the actual Release build and serialized full solution suite.

Require:

- Zero warnings.
- Zero errors.
- Zero failed tests.
- Zero skipped tests.

Execute unchanged deterministic V1 and V2 evaluations.

Preserve V1 6/6 and V2 10/10 with established evaluation metrics.

Routine tests, startup and ordinary deterministic paths must make zero live inference requests.

Record the expanded test inventory and digest.

Preserve relevant failed diagnostics.

## 12. Storage discipline

Starting primary workspace:

1,173,724,293 bytes.

Starting aggregate workspace:

1,493,438,666 bytes.

Previously measured external model cache:

Approximately 9,052,192,767 bytes.

Preserve the 3 GB primary ceiling and 500 MB reserve.

Reuse existing h171 and existing caches.

No new repository, clone, worktree, temporary Git repository, model or package cache.

Keep retained C191 evidence under 10 MB.

Keep generated build output under 100 MB.

After stopping C191-owned processes, execute standard supported Release cleanup.

C190 left 15,855,755 bytes of bin/obj output. Measure and classify retained build metadata, but do not start another broad cleanup assignment.

Report source-code growth, generated artifacts, reclaimed bytes, retained evidence and external cache separately.

Preserve all previous deletion restrictions.

## 13. Review and synchronization

Save:

docs/prompts/CODEXPROMPT191.md

results/reviews/CODEXPROMPT191-review.txt

Retain compact authoritative demonstration evidence.

Include:

- Live provider configuration.
- Execution authorization and preflight.
- Actual application responses.
- Independent adjudication.
- Review and trace retrieval.
- Actual model identity observations.
- Request consumption and provider usage.
- UI verification evidence.
- Regression results.
- Process lifecycle and shutdown receipts.
- Storage and cleanup results.
- Remaining product limitations.

Synchronize the existing topic branch following workflow-impact auditing.

## Constraints

No new model downloads, cloud inference, paid APIs, patient records, credentials, new dependencies, OrbWeaver runtime development, autonomous dispatch, GitHub Actions, PRs, deployment, main publication or milestone tag modification.

Do not weaken independent validation or human-review requirements.

## Final disposition

HCP_LIVE_AI_APPLICATION_DEMONSTRATION_VERIFIED

if the live application demonstration satisfies the preferred application outcomes, authorization boundaries and regression requirements, with the rendered UI verified.

HCP_LIVE_AI_APPLICATION_DEMONSTRATION_PARTIAL

if actual useful application inference is demonstrated safely but some functional or UI requirements remain unverified.

BLOCKED

if live execution cannot safely proceed or an execution-integrity boundary fails.

Stop for owner review before milestone publication or additional inference.
