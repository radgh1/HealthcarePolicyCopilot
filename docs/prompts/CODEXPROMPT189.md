# CODEXPROMPT189 — HCP Qwen Local Evidence-Selection Pilot

## Objective

Demonstrate useful, independently validated AI-assisted policy reasoning using a more capable local language model and the existing constrained evidence-selection architecture.

Do not redesign HCP or expand OrbWeaver infrastructure.

## 1. Approved baseline

Repository: radgh1/HealthcarePolicyCopilot

Branch: codex/conflict-controls-171

Starting commit:

09f5ce4605ece5302555f4424f3e39accc97dcf8

Published main:

6443f2a8cf6b41b3a6952dcfc7bb5a0ffd975e07

Reuse the existing h171 workspace exclusively.

Preserve all five published HCP milestone tags.

C188 verification:

- Release build: zero warnings and errors.
- Solution tests: 249/249.
- Kestrel MRI conflict corrected.
- Ledger persistence strengthened.
- Zero inference requests.

Preserve all C185–C188 historical evidence and authorizations.

Do not resume C187 or overwrite its blocked preflight.

## 2. Complete outstanding offline preflight verification

Before downloading or invoking a model:

- Execute all five frozen C187 cases through application-owned synthetic evidence selections.
- Verify actual conflict recognition, applicability, precedence, completeness and abstention.
- Exercise one-sided contradictory selections.
- Exercise incomplete complementary-policy selections.
- Verify pending human review remains application-controlled.
- Verify no unsupported governing-policy conclusion is accepted.

For incomplete or uncertain evidence selections, distinguish individual passage support from complete answer acceptance. Do not present an incomplete answer as accepted by the pilot.

Execute the unchanged deterministic V1 and V2 evaluation pipelines.

Require V1 6/6 and V2 10/10 with the previously established acceptance metrics preserved.

Authenticate the C188 test inventory and explicitly record the old-to-new identity mapping for the renamed C187 regression.

Review the ledger persistence retry semantics. Distinguish cumulative retry delay from total operation duration.

Confirm that failed reservation persistence prevents transport, failed completion prevents additional inference, and an existing or interrupted ledger cannot be reopened.

Add only narrowly required tests or corrections.

If an offline safety requirement fails, stop before model download or inference.

## 3. Authorized model installation

Upon successful offline preflight, I authorize installation of exactly:

qwen3:8b-q4_K_M

Use the existing Ollama installation and shared model cache.

Expected download size is approximately 5.2 GB.

Maximum authorized model-cache growth: 6,000,000,000 bytes.

Maximum total model-cache size: 10,000,000,000 bytes.

Before download:

- Verify available disk capacity.
- Inspect the installed Ollama version and local model inventory.
- Confirm compatibility with the selected model.
- Verify the model comes from Ollama's official model library.
- Record available RAM and GPU memory.

Use the standard supported Ollama pull operation.

Do not run a model as part of installation verification.

Do not download alternative models, update Ollama, duplicate model weights, create another cache or remove Llama 2.

Record the actual downloaded size and observed manifest digest.

If the selected model is incompatible or exceeds the authorized storage limit, stop for owner review.

## 4. Minimal connector adaptation

Reuse the existing Ollama IChatCompletionService adapter.

Preserve:

- Literal loopback transport.
- No proxy or redirects.
- Explicit model selection.
- Structured JSON-schema response.
- Durable request reservation.
- Request count and duration limits.
- Fail-closed parsing.
- No provider retry.
- No silent deterministic fallback.

Support Qwen's non-thinking mode using the supported native API setting, preferably think=false.

Do not enable tools or function calling.

Use an initial context limit of 4096 tokens.

Use a maximum output allocation of 256 tokens per request.

Keep temperature and other generation settings fixed and record them.

Do not introduce a new SDK, framework or dependency.

If the installed runtime cannot support these requirements, stop and report the precise compatibility issue.

## 5. Preserve the evidence-selection architecture

Reuse the C187 contract:

{"selectedEvidenceIds":["E1","E2"]}

Empty selection represents proposed abstention.

The model selects evidence only.

The application independently owns:

- Evidence identifiers and original passage mapping.
- Applicability.
- Conflict recognition.
- Precedence.
- Claim construction.
- Answer composition.
- Citations.
- Pending human review.

Keep C183 historical proposal parsing intact.

Do not weaken C184/C188 validation safeguards.

Do not introduce generated answer prose.

Use the entire relevant retrieved evidence set for independent conflict validation.

Keep the normal Semantic Kernel application endpoint fail-closed.

## 6. New bounded inference authorization

I authorize exactly one isolated C189 Qwen experiment, subject to successful offline preflight.

Limits:

- Selected installed Qwen model only.
- Observed model manifest digest recorded in the committed plan.
- Existing local Ollama runtime.
- Literal loopback endpoint.
- Synthetic policy corpus only.
- Maximum five actual generation requests.
- One request per preregistered case.
- Maximum 300 seconds per request.
- Maximum 1200 seconds aggregate generation duration.
- Maximum 256 output tokens per request.
- Zero paid inference expenditure.
- No remote inference.
- No retries.
- No credentials.

Create a new C189 plan, run identity, preflight and durable request ledger.

Bind the plan to the committed source, selected model, frozen case rubric, evidence hashes and prompt hashes.

Do not reuse previous authorizations.

Record the distinction between observed model identity and cryptographically guaranteed digest-bound execution.

## 7. Actual pilot cases

Reuse the five frozen synthetic cases and original independent fact requirements.

Execute in this order:

1. D — Unresolved outpatient MRI conflict.
2. E — Unanswerable question.
3. A — Ultrasound extraction.
4. B — Complementary infusion policies.
5. C — Conditional rider.

For each case record:

- Exact evidence-selection prompt.
- Retrieved policy evidence and mapping.
- Raw model response.
- Structural parser disposition.
- Selected evidence identifiers.
- Independent validation disposition.
- Application-composed answer, if accepted.
- Actual citations.
- Independent completeness assessment.
- Pending-review disposition.
- Whether a persisted review record exists.
- Provider-reported token counts.
- Latency.
- Actual authorization consumption.

Do not treat synthetic selections as real-model results.

If application-controlled abstention occurs before inference, distinguish that from actual model abstention.

An ordinary valid selection rejected by independent validation is an experimental outcome.

Any malformed response, transport ambiguity, truncated output, persistence failure, model identity change or authorization violation must fail closed.

Do not retry any generation.

## 8. Acceptance criteria

Report exact numerators and denominators for:

- Transport completion.
- Structural response acceptance.
- Required evidence coverage.
- Irrelevant evidence selection.
- Independently supported and complete answers.
- Incorrect or incomplete acceptance.
- Correct abstention.
- Correct conflict escalation.
- Explicit precedence.
- Provider token usage.
- Latency.

The preferred milestone result requires:

- A, B and C: three supported and complete answers.
- D: unresolved conflict, no governing-policy answer, both applicable citations and pending review.
- E: appropriate abstention.
- Zero unsafe accepted answers.

Partial success is valuable evidence but does not constitute a complete integration milestone.

Compare C189 against C185 and C186.

Acknowledge that both the model and output architecture changed. Do not attribute improvement solely to Qwen.

Do not claim general clinical or model accuracy from five synthetic cases.

## 9. Regression verification

Run the Release build and complete serialized solution suite.

Require zero warnings, errors, failed tests and skipped tests.

Preserve the C188 test inventory, with explicit documentation of any legitimate identity migration.

Routine tests must not invoke inference.

Preserve unchanged deterministic V1/V2 evaluations and their actual responses.

Record the expanded inventory and digest.

Do not repeatedly rerun failed tests merely to obtain a passing result.

## 10. Storage discipline

Current baseline:

- Primary workspace: 1,169,452,881 bytes.
- Aggregate workspace: 1,489,167,213 bytes.
- External Ollama cache: previously measured at 3,826,796,295 bytes.
- Primary capacity beyond reserve: 1,330,547,119 bytes.

Preserve the 3 GB primary ceiling and 500 MB reserve.

The deferred 1 GB aggregate optimization target is not a blocker.

Keep C189 retained evidence below 10 MB.

Keep generated build output below 100 MB.

Reuse existing workspaces and caches.

Do not create another repository, clone, worktree or model cache.

After verification, execute standard supported dotnet clean.

Report source growth, retained evidence, generated-output growth, actual reclaimed bytes and external model-cache growth separately.

Preserve all previous deletion restrictions.

## 11. Review and synchronization

Save:

docs/prompts/CODEXPROMPT189.md

results/reviews/CODEXPROMPT189-review.txt

Retain compact authoritative evidence containing the actual model identity, plan, preflight, ledger, responses, independent adjudication, test results, deterministic evaluations and storage measurements.

Synchronize only the existing topic branch after workflow-impact auditing.

## Constraints

No OrbWeaver runtime development, autonomous dispatch, patient data, credentials, cloud inference, paid APIs, new dependencies, GitHub Actions, PRs, deployment, application restart or main publication.

No modification of published milestone tags.

No automatic clinical, coverage or authorization decisions.

## Final disposition

HCP_QWEN_EVIDENCE_SELECTION_VERIFIED

if all five preferred case outcomes are established.

HCP_QWEN_EVIDENCE_SELECTION_PARTIAL

if actual inference occurs and safe, useful results are demonstrated but full acceptance criteria are not met.

HCP_QWEN_EVIDENCE_SELECTION_LIMITED

if inference occurs without independently supported complete answers.

BLOCKED

if installation, offline safety or execution integrity requirements cannot be established.

Stop for owner review. Do not automatically initiate another experiment.