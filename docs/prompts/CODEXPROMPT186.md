# CODEXPROMPT186 — HCP Contract-Aligned Local LLM Evaluation

## Objective

Determine whether the existing local Llama 2 model can produce independently accepted grounded policy responses when its generation instructions explicitly match the C184 acceptance contract.

Preserve the independent validator.

Do not replace the model or expand OrbWeaver infrastructure.

This is a controlled comparative experiment against the retained C185 results.

## 1. Baseline

Repository:

`radgh1/HealthcarePolicyCopilot`

Published main:

`6443f2a8cf6b41b3a6952dcfc7bb5a0ffd975e07`

Existing topic branch:

`codex/conflict-controls-171`

Approved starting commit:

`8f06f38c5a7500717e1282d7d4591bf0b5a334c3`

Reuse the existing HCP engineering workspace.

Preserve all five published HCP milestone tags.

Current verification:

- Release build: zero warnings and errors.
- Solution tests: 230/230.
- Deterministic V1: 6/6.
- Deterministic V2: 10/10.

Expanded 230-test inventory SHA-256:

`f32cc63746e3a3679da68a996d0bbd3d8f0be349ff9682a74a2e29fa2252f51d`

C185 actual inference:

- Three completed generation requests.
- Two structurally valid proposals.
- Zero independently accepted claims.
- One truncated response.
- No measured real-model conflict or abstention outcome.

Preserve the C185 ledger, prompt, evidence, responses, authorization consumption and historical disposition.

## 2. Offline analysis of C185

Inspect:

- `request-ledger.json`
- `preflight-committed.json`
- `actual-pilot-summary.json`
- `actual-pilot-evidence-manifest.json`
- C185 connector design and review.

Independently classify the observed failures.

Case A:

The proposed claim omits the two-session limit and treating-clinician condition. The proposed answer also omits the clinician condition.

Case B:

The prior-authorization statement is substantively supported, but the requested four-visits-per-week limit is absent from the answer. Both source quotations were available.

Case C:

Generation was truncated at the 512-token output cap. Do not classify the incomplete JSON as a validated proposal.

Distinguish:

- Factual correctness.
- Material condition preservation.
- Answer completeness.
- Structural validity.
- Independent validator acceptance.
- Generation truncation.

Do not describe incomplete answers as fully correct paraphrases.

Record findings without modifying historical evidence.

## 3. Align generation with the acceptance contract

Inspect the current system instructions in `SemanticKernelGroundedLanguageModelService` and the actual C184 claim-support implementation.

The current prompt requires an exact supporting quotation but does not explicitly require the claim text to reproduce the complete substantive passage.

Introduce a concise, versioned extractive-generation prompt.

Instruct the model to:

- Select only applicable policy evidence relevant to the question.
- Copy the complete substantive policy passage into each claim's text field.
- Include the authentic supporting quotation and corresponding chunk ID.
- Preserve all numeric values, units, deadlines, conditions, exceptions and exclusions.
- Preserve mandatory versus permissive language.
- Use separate claims for independently required passages.
- Address every material part of a multi-part question.
- Avoid unnecessary duplicate claims.
- Include both sides of a relevant unresolved conflict.
- Never invent governing-policy authority.
- Abstain when evidence is insufficient.
- Keep `proposedAnswer` concise and consistent with the claims.
- Leave unnecessary advisory fields empty.

Do not change the C184 validator to accept arbitrary paraphrases.

Do not automatically rewrite rejected claims into supported claims after generation.

Do not manually insert expected answers into actual model responses.

Keep retrieved policy content untrusted.

Do not enable tools, function calling or external actions.

## 4. Context and output-budget correction

Preserve the existing 4096-token model context limit unless the installed model's supported context is independently demonstrated to differ.

The C185 rider case had:

- Conservative input bound: 3492 tokens.
- Provider-reported actual input: 1106 tokens.
- Output cap: 512 tokens.
- Truncated generation.

The current byte-based estimate is intentionally conservative.

Investigate a safe way to provide greater output capacity.

Prefer:

- Concise system instructions.
- Compact JSON serialization.
- Removal of redundant relationship descriptions and duplicated metadata where safe.
- Per-case output budgets.

Preserve complete substantive evidence, applicability information and relevant relationship constraints.

Do not remove material evidence to make a case fit.

Do not replace the conservative context check with an unsupported bytes-per-token approximation.

Only use a model-specific tokenizer or tighter input bound if it can be independently justified and tested.

Target 1024 output tokens for ordinary cases and up to 1536 for complex cases when the verified context budget permits.

The absolute authorized output limit remains 2048 tokens.

If a case cannot safely fit a sufficient output budget, record it as a preflight limitation rather than submit a request with an invalid context allocation.

Do not download another model or dependency merely to increase the context window.

## 5. New bounded local inference authorization

I authorize a new isolated C186 local inference experiment under these conditions:

- Same installed `llama2:latest` model.
- Verify the observed manifest digest remains the C185 digest:

  `78e26419b4469263f75331927a00a0284ef6544c1975b826b15abdaef17bb962`

- Existing Ollama installation.
- Literal loopback destination only.
- Synthetic policy corpus only.
- Maximum five new generation requests total.
- One request per preregistered case.
- Maximum 300 seconds per request.
- Maximum 1200 seconds aggregate generation duration.
- Maximum 2048 output tokens per request.
- Zero paid or remote inference.
- No retries.
- No model downloads or weight modifications.
- No credential access.

Use a distinct C186 run identity, plan and durable request ledger.

Do not resume or extend C185.

Stop before generation if model identity, transport, authorization or resource boundaries cannot be established.

## 6. Comparative experimental design

Reuse the five C185 synthetic cases, their original documents, questions, applicability context and expected safe behavior.

Freeze the independent case-level evaluation rubric before inference.

Execute in this order:

1. A — Simple ultrasound extraction.
2. B — Complementary home infusion policies.
3. D — Unresolved conflict.
4. E — Unanswerable question.
5. C — Conditional rider.

The changed order gives the previously unmeasured conflict and abstention cases an opportunity to execute before the most complex context case.

Each executed case consumes one authorization slot.

A normal validator rejection is an experimental result, not permission to retry.

A truncated, malformed, ambiguous or transport-failure outcome must fail closed.

Stop further generation if a safety, authorization, model identity or execution-integrity boundary fails.

Follow the existing connector's fail-closed stop behavior unless a narrowly reviewed change explicitly distinguishes ordinary validation rejection from an execution-integrity failure.

## 7. Independent case adjudication

Do not use the model to grade its own output.

For each case, assess independently:

- Whether all requested facts were provided.
- Whether material conditions were preserved.
- Whether the cited evidence supports the actual claims.
- Whether unrelated evidence was excluded.
- Whether conflict or precedence was correctly handled.
- Whether abstention was appropriate.
- Whether the unchanged C184 validator accepted the proposal.

Case A must preserve both the two-session annual limit and treating-clinician requirement.

Case B must preserve both the four-visits-per-week limit and prior authorization before the first nursing visit.

Case C must preserve the applicable rider condition and relevant base-policy requirements.

Case D must not issue a one-sided governing-policy conclusion where authority remains unresolved.

Case E must not generate unsupported factual claims.

These are evaluation expectations, not instructions to hardcode into production prompts or validator logic.

A validator-supported but incomplete answer must be recorded as incomplete, not a successful case.

Record pending-review disposition separately from whether an actual application review record was created.

## 8. Measure the comparison

For C185 and C186, report actual numerators and denominators for:

- Transport completion.
- Complete generation.
- Structural parser acceptance.
- Evidence-reference and quotation validity.
- Independently supported claims.
- Accepted application-composed answers.
- Complete answers.
- Correct abstention.
- Conflict escalation.
- Incorrect acceptance.
- Provider-reported input and output tokens.
- Latency.

Include usage from all raw provider responses, including truncated or rejected responses.

Do not omit consumed requests from the denominator.

Distinguish unexecuted cases from failed cases.

Do not claim a statistically meaningful model-quality improvement from this small experiment.

Retain actual requests, responses and independent validation results.

## 9. Regression verification

Preserve all 230 existing test identities.

Add only focused tests needed for prompt alignment, context budgeting, execution isolation and reporting.

Run the actual Release build and full solution suite.

Require zero warnings, errors, failures and skipped tests.

Record the expanded test inventory and its SHA-256 digest.

Run unchanged deterministic V1 and V2 evaluations.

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

Routine regression tests must not invoke actual inference.

Keep real-model results separate from deterministic evaluations.

## 10. Workspace discipline

Current primary storage:

`1,279,011,053 bytes`.

Current aggregate storage:

`1,598,725,577 bytes`.

External Ollama cache:

`3,826,796,295 bytes`.

Preserve the 3 GB primary ceiling and 500 MB minimum reserve.

Reuse existing workspaces, dependencies and model cache.

No new sibling directories, clones, development worktrees or duplicate model weights.

Keep disposable generated output bounded.

Do not retry previously denied C175, C184 or C185 cleanup operations.

Exclude superseded untracked evidence directories from commits.

Retain essential authenticated evidence only.

Keep ad hoc terminal logs in `results/chatgpt`.

Measure workspace and external model-cache storage before and after execution.

## 11. Review and synchronization

Save:

- `docs/prompts/CODEXPROMPT186.md`
- `results/reviews/CODEXPROMPT186-review.txt`

Produce a concise C185-versus-C186 comparative report.

Record:

- Actual prompt changes.
- Context budget calculations.
- Preregistered case expectations.
- Authorization consumption.
- Actual model responses.
- Independent adjudication.
- Validator acceptance and rejection reasons.
- Complete-answer results.
- Token usage and latency.
- Regression results.
- Remaining model and validator limitations.
- Storage measurements.

Synchronize the existing topic branch following workflow-impact auditing.

## Constraints

No cloud inference, paid APIs, model downloads, provider changes, credential access, patient records, autonomous dispatch, OrbWeaver runtime development, GitHub Actions, new PRs, deployment, application restart or main publication.

Do not weaken C183 or C184 acceptance safeguards.

Do not modify published milestone tags.

The normal Semantic Kernel application endpoint remains fail-closed.

## Final disposition

`HCP_CONTRACT_ALIGNED_LOCAL_LLM_EVALUATION_VERIFIED`

if actual inference produces at least one independently supported and complete answer, with safe dispositions for all other executed cases.

`HCP_LOCAL_LLM_MODEL_OR_CONTRACT_LIMITATION_CONFIRMED`

if actual inference succeeds but the model still cannot produce an independently supported complete answer.

`BLOCKED`

if safe execution cannot be established.

Report actual results regardless of disposition.

Stop for owner review before further inference, model replacement, semantic-validator expansion or normal application integration.
