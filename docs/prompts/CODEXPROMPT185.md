# CODEXPROMPT185 — HCP Local Ollama Integration and First Real LLM Inference

## Objective

Connect HealthcarePolicyCopilot to an actual locally installed language model.

Exercise the existing structured proposal parser and independent application validator against genuine model-generated output.

This is an experimental synthetic-data pilot, not production integration.

Continue supervised Codex engineering. OrbWeaver autonomous runtime development remains suspended.

## 1. Baseline

Repository: `radgh1/HealthcarePolicyCopilot`

Published main: `6443f2a8cf6b41b3a6952dcfc7bb5a0ffd975e07`

Published milestone: `hcp-multidocument-reasoning-v1`

Existing topic branch: `codex/conflict-controls-171`

Approved starting commit: `27050d98d574b8035656c30c31276628acc506b4`

Reuse the existing HCP engineering workspace at `OrbWeaver/.worktrees/h171`.

Preserve all five published HCP milestone tags.

Baseline verification:

- Release build: zero warnings and errors.
- Solution tests: 208/208.
- Deterministic V1: 6/6.
- Deterministic V2: 10/10.
- Zero previous live inference calls in the HCP integration phase.

Expanded 208-test inventory SHA-256: `d413781dafc2b0d6d5ba973c5f091dbe7415ed4ccd001a48c674b7ff704e5426`

## 2. Explicit bounded local inference authorization

I authorize actual local Ollama inference exclusively for this HCP experimental assignment under the following conditions:

- Existing local Ollama installation.
- Existing, fully local model already installed.
- Loopback endpoint only.
- Synthetic policy documents and synthetic questions only.
- Maximum five generation requests total, including smoke tests and failed requests.
- One generation request per pilot case.
- No automatic retries.
- Maximum 300 seconds per generation request.
- Maximum 1,200 seconds aggregate generation duration.
- Maximum output limit of 2,048 tokens per request, reduced where model limitations require.
- Zero paid API expenditure.
- No remote or cloud inference.
- No model downloads.
- No provider credential access.

The inference authorization applies only to this supervised HCP assignment.

It is not an OrbWeaver Stage A12 authorization and does not authorize any autonomous engineering execution.

Stop before inference if these boundaries cannot be established.

## 3. Inspect the installed Ollama environment

Use supported read-only local inspection.

Determine:

- Installed Ollama version.
- Whether the local service is available.
- Actual loopback endpoint.
- Installed model inventory.
- Local model names and manifest digests.
- Model size and quantization.
- Supported context length.
- Available memory and accelerator information where obtainable.
- Structured output capability.

Prefer the best suitable already-installed local instruction-following model.

Do not assume `llama2:latest` is still installed.

Do not invoke cloud-backed model aliases or models requiring remote execution.

Verify the selected model is present locally and its execution can remain local.

Do not pull, create, update or replace model weights.

If no suitable local model exists, report the specific blocker and a recommended model for separate owner approval.

## 4. Minimal compatible connector

Review the official Ollama native chat API and Semantic Kernel chat-completion contract.

Retain .NET 8 and the existing `Microsoft.SemanticKernel.Abstractions` 1.22.0 dependency.

Prefer a minimal Infrastructure-layer Ollama implementation of `IChatCompletionService` using existing .NET `HttpClient` capabilities.

Do not introduce preview packages, a framework upgrade, another SDK or a new orchestration framework.

Implement only the connector functionality needed by the actual pilot.

Use:

- `POST /api/chat`.
- Explicit selected local model identifier.
- Non-streaming response.
- Existing HCP structured proposal JSON schema in the `format` field.
- Explicit context and output limits.
- Temperature zero or a documented equivalent supported setting.
- Cancellation and timeout.
- No tools or function calling.

Translate the response into the existing Semantic Kernel completion abstraction.

Record actual `prompt_eval_count`, `eval_count` and provider timing metadata when supplied.

Do not label estimated counts as provider-reported usage.

Do not silently repair truncated or invalid output.

## 5. Local transport and authorization safeguards

Keep live inference unavailable in the normal application question flow.

The local pilot must use an explicit isolated execution entry point.

Do not register a live connector in the ordinary application host.

Do not make application startup, ordinary API requests or deterministic evaluation endpoints trigger inference.

Enforce:

- Literal loopback destination.
- No external endpoint.
- No HTTP redirects.
- No proxy forwarding.
- No credential discovery.
- No cloud fallback.
- No silent deterministic fallback.
- No tool calls.
- No model-pull endpoint.
- Bounded request and response sizes.
- Generation request-count and duration accounting.

Use a request ledger so failures and timeouts count against the authorization limit.

Do not retry an ambiguous execution.

Keep ordinary C183 offline synthetic tests separate from actual local inference.

## 6. Reuse the actual HCP pipeline

Exercise the real implementation rather than create a disconnected demonstration script.

The pilot must use:

1. Existing synthetic policy ingestion or indexed fixture preparation.
2. Actual HCP retrieval.
3. Applicability filtering.
4. Policy evidence relationships.
5. Shared production structured prompt construction.
6. Semantic Kernel `IChatCompletionService`.
7. Actual Ollama inference.
8. C183 structured proposal parser.
9. C184 independent proposal validator.
10. Application-controlled answer composition or abstention.
11. Citations and pending-review disposition.

Factor shared request construction only where necessary.

Do not duplicate the parser or independent validator in the pilot harness.

The exact selected model, request payload and response must be attributable to the execution.

Do not use synthetic completions as replacements for failed actual model responses.

## 7. First real inference pilot

Before generation, record the planned cases and their expected safe behavior.

Use a small independently named synthetic corpus compatible with the selected model's context limits.

Execute up to five cases:

A. Simple applicable policy extraction.

B. Multi-document complementary policy reasoning.

C. Conditional rider or explicit precedence with material applicability conditions.

D. Genuine unresolved policy conflict.

E. Unanswerable question requiring abstention.

Use complete substantive passages sized appropriately for the first local experiment.

Do not weaken C184 validation or omit material evidence to obtain passing results.

For each executed case, retain:

- Question.
- Evidence identifiers and actual passages.
- Evaluation date, jurisdiction and plan type.
- Expected behavior recorded before inference.
- Selected model name and observed digest.
- Exact prompt or securely retained prompt record.
- Actual raw response.
- Structural parser result.
- Independent validation disposition.
- Claim-level validation results.
- Application-composed answer, if accepted.
- Actual citations.
- Human-review disposition.
- Provider-reported token counts, when available.
- End-to-end latency.
- Failure classification.

Record model identity before and after the pilot.

Distinguish observed manifest identity from cryptographically guaranteed digest-bound execution.

Do not claim guarantees unsupported by the installed runtime.

## 8. Evaluation and success criteria

Measure separately:

- Transport completion rate.
- Valid structured proposal rate.
- Evidence-reference and quotation validity.
- Independent claim acceptance rate.
- Appropriate abstention rate.
- Conflict escalation behavior.
- Unsupported claim rejection.
- Incorrect acceptance count.
- Correct but unsupported-by-validator paraphrase count, where independently established.
- Actual token usage.
- Latency.

A rejected real-model answer is useful evidence and is not automatically an engineering failure.

Never weaken the validation gate to improve acceptance rates.

Do not claim that the small pilot establishes general model accuracy.

The preferred result is at least one independently supported real-model proposal, with safe dispositions for every other executed case.

If actual inference succeeds but no proposal passes validation, report that result accurately as a model or acceptance-contract compatibility limitation.

## 9. Regression verification

Preserve all existing 208 test identities.

Add focused tests for:

- Loopback-only transport.
- Rejection of remote endpoints and redirects.
- No proxy forwarding.
- Request serialization.
- JSON schema transmission.
- Model identity handling.
- Actual provider token-usage mapping.
- Missing or malformed provider metadata.
- Timeout and cancellation.
- Truncated output rejection.
- Request-count limits.
- No retry behavior.
- Live pilot isolation from normal application startup.
- Deterministic evaluation isolation.
- No silent fallback.
- Actual parser and validator reuse.

Use local test doubles for routine connector regression tests.

Routine tests must not initiate live inference.

Run the real Release build and full solution suite.

Require:

- Zero warnings, errors, failed tests or skipped tests.
- All original 208 identities preserved.

Record the expanded test inventory and its SHA-256 digest.

Execute unchanged deterministic V1 and V2 evaluations.

Preserve:

- V1: 6/6.
- V2: 10/10.
- Citation precision and coverage: 10/10.
- Explicit precedence: 3/3.
- Conflict recognition: 2/2.
- Unresolved escalation: 2/2.
- Mandatory human review: 3/3.
- No-answer accuracy: 4/4.
- Recall@5: 11/11.
- Q10 correction: 1/1.

Keep actual Ollama pilot evidence separate from deterministic benchmark evidence.

## 10. Workspace and resource discipline

Current primary storage: `1,275,988,065` bytes.

Current aggregate storage: `1,595,702,589` bytes.

Preserve the 3 GB primary ceiling and 500 MB reserve.

Reuse the existing HCP workspace and shared package cache.

No new sibling directories, development worktrees, redundant clones or model caches.

Do not create persistent duplicate model weights.

Retain essential authenticated execution evidence only.

Keep temporary build and evaluation output bounded.

The previously denied C175 deletions and seven superseded C184 output directories must not be retried or removed using alternate methods.

Preserve active build-server diagnostics.

Keep ad hoc terminal output in `results/chatgpt`.

Measure primary and aggregate workspace storage before and after execution.

Report external model-cache size separately without duplicating or claiming ownership of shared storage.

## 11. Review and synchronization

Save:

- `docs/prompts/CODEXPROMPT185.md`
- `results/reviews/CODEXPROMPT185-review.txt`

Produce a concise connector design note and actual pilot evidence manifest.

Record:

- Local environment and selected model.
- Connector implementation.
- Authorization limits and actual usage.
- Exact executed cases.
- Actual inference responses.
- Independent validation results.
- Accepted and rejected proposal counts.
- Token usage and latency.
- Regression verification.
- Model and validator limitations.
- Storage changes.
- Remaining requirements for comparative LLM evaluation.

Synchronize the existing topic branch after workflow-impact auditing.

## Constraints

No cloud inference, paid APIs, model downloads, external credentials, patient records, autonomous dispatch, OrbWeaver runtime development, GitHub Actions, new PRs, deployments, application restarts or main publication.

No weakening of C183 or C184 safeguards.

No automatic final clinical, coverage or authorization decisions.

Do not modify published milestone tags.

## Final disposition

Use the most accurate applicable status:

`HCP_FIRST_REAL_LOCAL_LLM_INFERENCE_VERIFIED`

if at least one actual model proposal completes the full pipeline and is independently supported.

`HCP_REAL_LOCAL_LLM_INFERENCE_OBSERVED_VALIDATION_LIMITED`

if real inference occurs but independently supported output is not achieved.

`BLOCKED`

if the connector or authorized inference cannot execute safely.

Report actual results in all cases.

Stop for owner review before additional inference, model downloads, comparative evaluation or normal application integration.
