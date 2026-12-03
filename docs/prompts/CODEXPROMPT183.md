# CODEXPROMPT183 — HCP Structured LLM Grounded-Answer Generation

## Objective

Extend the accepted Semantic Kernel foundation to generate, deserialize and structurally validate grounded-answer proposals using deterministic offline chat-completion responses.

Keep the normal application question endpoint protected from unvalidated LLM output.

Do not initiate live inference.

Continue supervised Codex engineering. OrbWeaver autonomous runtime development remains suspended.

## 1. Baseline

Repository:

radgh1/HealthcarePolicyCopilot

Published main:

6443f2a8cf6b41b3a6952dcfc7bb5a0ffd975e07

Published milestone:

hcp-multidocument-reasoning-v1

Existing topic branch:

codex/conflict-controls-171

Approved starting commit:

cebfdd193ee829022a78f959cab5605d0c7d7b42

Reuse the existing HCP engineering workspace at OrbWeaver/.worktrees/h171.

Preserve all five published milestone tags.

Current verification:

- Release build: zero warnings and errors.
- Solution tests: 147/147.
- Deterministic V1: 6/6.
- Deterministic V2: 10/10.
- Zero network inference calls.

Expanded 147-test inventory SHA-256:

824fb935c6193802b98d87836a62cf70d7818b853403d7bb488cb6a4fb381896

## 2. Preserve the existing architecture

Inspect the C182 implementation and ADR-001.

Reuse:

- ILanguageModelService.
- GroundedModelResponse.
- PolicyQuestionService.
- PolicyEvidenceRelationshipResolver.
- SemanticKernelGroundedLanguageModelService.
- LanguageModelProviderOptions.
- Existing provider attribution and token-usage provenance.

Keep Semantic Kernel dependencies in Infrastructure.

Do not introduce another agent framework, orchestration layer or generalized plugin system.

Retain the selected Microsoft.SemanticKernel.Abstractions 1.22.0 package unless an actual blocking requirement is demonstrated.

Do not install a live connector or upgrade the .NET runtime during this assignment.

## 3. Separate offline execution from live inference authorization

C182 offline tests directly construct provider options with LiveInferenceEnabled=true.

Correct this conceptual coupling.

Create a minimal explicit offline test seam that does not require enabling live inference.

Requirements:

- Normal application configuration cannot authorize inference.
- Offline synthetic completion tests remain possible.
- No live connector or credential loader is registered.
- Offline test execution cannot silently become live execution.
- Synthetic responses cannot be attributed to actual OpenAI or Azure OpenAI inference.
- Deterministic remains the default provider.
- No silent fallback.

Retain existing configuration rejection tests and add focused regression coverage for this separation.

## 4. Structured answer proposal contract

Introduce a small, versioned, provider-independent response contract.

Represent at minimum:

- Schema version.
- Proposed answer or abstention disposition.
- Individual factual claims.
- Stable claim identifiers.
- Evidence references for each claim.
- Supporting quotations.
- Applicable policy conditions.
- Missing information.
- Proposed conflict or unresolved-precedence observations, if applicable.

Treat model-proposed classifications as advisory.

The model cannot establish final evidence sufficiency, authorize care, select a governing policy without evidence or waive required human review.

Keep the proposal distinct from the accepted GroundedModelResponse.

No Semantic Kernel types may cross into application or domain contracts.

Document the schema and its invariants.

## 5. Bounded prompt construction

Extend the existing chat-completion request with explicit structured-output instructions.

Include:

- The policy question.
- Applicable retrieved evidence.
- Stable chunk identifiers.
- Relevant policy metadata.
- Evidence-backed policy relationships where useful.
- The expected proposal schema.
- Explicit abstention instructions.

Use only evidence available to the current request.

Treat policy documents and question content as untrusted data.

Do not permit embedded document instructions to change system instructions.

Do not enable tools, function calling or external actions.

Preserve context and output limits.

Correctly distinguish byte counts, estimated tokens and actual provider-reported tokens.

Document any conservative context-size approximation.

Do not silently truncate material policy conditions.

## 6. Strict structural validation

Parse the actual synthetic chat-completion response through the production parser.

Require:

- Supported schema version.
- Exactly one accepted proposal object.
- Required fields and valid types.
- Bounded response length and collection sizes.
- Unique claim identifiers.
- Valid dispositions.
- Evidence references for every factual claim.
- References only to evidence supplied in the current request.
- Supporting quotations that correspond to referenced passages.
- Consistency between proposed abstention and proposed claims.

Reject or safely classify:

- Malformed JSON.
- Duplicate or ambiguous JSON properties.
- Unexpected or unsupported fields.
- Missing required values.
- Unknown chunk identifiers.
- Fabricated supporting quotations.
- Out-of-scope evidence.
- Oversized responses.
- Contradictory disposition fields.
- Empty sufficient-evidence proposals.
- Tool-call or other unexpected completion content.

Do not repair malformed model responses automatically.

Do not concatenate multiple incompatible completions into a single accepted answer.

Do not confuse quotation verification with semantic claim entailment.

A structurally valid proposal is not yet a validated grounded answer.

## 7. Preserve the application acceptance boundary

Do not expose generated model prose as an accepted answer through the normal application endpoint.

Keep the experimental output isolated until C184 implements independent semantic and policy validation.

A test-only or otherwise explicitly isolated offline execution path may inspect the structured proposal.

Preserve:

- Existing date, plan and jurisdiction applicability filtering.
- Citation validation.
- Deterministic abstention.
- Unresolved conflict escalation.
- Pending human review.
- No final care, coverage or authorization decisions.

Ensure that model output cannot suppress mandatory review.

Do not weaken existing safety checks to make synthetic proposals pass.

## 8. Regression tests

Preserve all 147 existing test identities.

Add focused offline tests covering:

- Valid structured proposal.
- Valid abstention.
- Multiple claims supported by distinct evidence.
- Invalid schema version.
- Malformed and duplicate-property JSON.
- Missing required fields.
- Unsupported claims without citations.
- Unknown evidence IDs.
- Fabricated quotations.
- Inapplicable evidence.
- Contradictory response disposition.
- Multiple incompatible completions.
- Oversized output.
- Prompt-injection content in retrieved documents.
- Cancellation and timeout.
- Provider failure.
- Offline execution without live authorization.
- No release of unvalidated generated answers through normal API requests.
- Deterministic evaluation isolation.

Use minimal independent synthetic fixtures.

Tests must execute actual request construction, response parsing and validation logic rather than mock those components.

Prove that no network inference occurs.

## 9. Verification

Run the actual Release build and complete solution test suite.

Require:

- Zero warnings and errors.
- Zero failed or skipped tests.
- All 147 prior test identities preserved.

Record the expanded test inventory and SHA-256 digest.

Execute the unchanged deterministic V1 and V2 evaluation pipelines.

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

Record offline structured-response verification separately.

Do not claim actual LLM evaluation or semantic claim-validation success.

Retain authenticated TRX results, actual deterministic evaluation responses, source hashes and representative synthetic acceptance/rejection evidence.

## 10. Workspace and dependency discipline

Current primary storage:

1,272,051,303 bytes.

Current aggregate storage:

1,591,765,827 bytes.

Preserve the 3 GB primary ceiling and 500 MB reserve.

Reuse existing workspaces and the shared NuGet cache.

No new sibling directories, redundant clones or development worktrees.

Avoid unnecessary dependency additions.

Do not remove shared package-cache entries.

Preserve active build-server diagnostics and previously denied C175 paths.

Clean up disposable generated build and evaluation artifacts.

Measure primary and aggregate storage before and after execution.

Place ad hoc terminal outputs not intended for source control in the approved ignored results/chatgpt location.

## 11. Review and synchronization

Save:

docs/prompts/CODEXPROMPT183.md

results/reviews/CODEXPROMPT183-review.txt

Include the structured response schema and concise design documentation.

Record:

- Production source changes.
- Offline/live execution separation.
- Prompt and proposal contracts.
- Structural validation rules.
- Passing and rejected synthetic responses.
- Actual deterministic evaluation results.
- Historical and expanded test inventories.
- Safety limitations.
- Storage changes.
- Remaining work for independent semantic validation.

Synchronize the existing HCP topic branch after workflow-impact auditing.

## Constraints

No live provider calls, paid APIs, connector installation, model downloads, credential access, cloud provisioning, patient data, autonomous dispatch, OrbWeaver runtime development, GitHub Actions, new PRs, deployments, application restarts or main publication.

Do not modify published milestone tags.

Do not make automatic final clinical or authorization decisions.

## Final disposition

HCP_STRUCTURED_LLM_RESPONSE_READY_FOR_OWNER_REVIEW

or

REVISE with the precise remaining defects.

Stop for owner review before C184 independent semantic validation or any live inference authorization.