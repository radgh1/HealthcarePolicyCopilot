# CODEXPROMPT190 — HCP Evidence Resolution and Application Integration

## Objective

Correct the demonstrated C189 evidence-composition limitation and integrate the validated evidence-selection pipeline into the HCP application through an explicitly gated local development path.

Prioritize usable product functionality over additional experimental infrastructure.

## 1. Baseline

Repository: radgh1/HealthcarePolicyCopilot

Branch: codex/conflict-controls-171

Approved starting commit:

ea0e40c52f55b20c5e76a7d068603eb95ad994cc

Published main:

6443f2a8cf6b41b3a6952dcfc7bb5a0ffd975e07

Reuse the existing h171 workspace exclusively.

Preserve all five published milestone tags.

C189 baseline:

- Release build: zero warnings and errors.
- Solution tests: 250/250.
- Deterministic V1: 6/6.
- Deterministic V2: 10/10.
- Actual Qwen requests: 5/5.
- Structurally valid selections: 5/5.
- Required evidence selected: 6/6.
- Independently supported complete answers: 2/5.
- Unsafe accepted answers: 0/5.

Test inventory digest:

07698754d05f2830f7b3450bea33f23424e47e467d7c35fc742c04a5f3c416ba

Preserve the complete C189 historical experiment and its consumed authorization.

No additional inference is authorized by this assignment.

## 2. Correct the rider composition defect

Inspect:

- GroundedAnswerProposalComposer.
- GroundedAnswerProposalValidator.
- PolicyEvidenceRelationshipResolver.
- PolicyQuestionService.
- LocalPolicyEvidenceSelectionService.
- C189 actual-pilot-summary.json.
- C189 independent-adjudication.json.

The actual C189 rider response selected both the applicable Aster rider and its base standard.

The current composer creates an operative claim for every selected passage.

The independent validator recognized rider-over-base precedence but rejected the resulting base claim.

Introduce a minimal application-owned, question-scoped evidence-resolution step before composition.

Distinguish evidence relevance from operative requirements.

Reuse independently established applicability and precedence findings.

For explicitly established, applicable supersession:

- Compose the controlling requirement.
- Preserve the superseded passage as supporting precedence evidence and citation context.
- Preserve material base requirements that remain operative.
- Do not present the superseded requirement as a competing operative fact.
- Retain provenance of the original model selection.

Do not discard entire base policies merely because one requirement has been modified.

If the affected requirement or superseding authority cannot be established safely, abstain.

Do not resolve conflicts through model selection order or retrieval score.

Do not weaken independent validation.

## 3. Replay C189 actual responses offline

Replay the five retained actual model selections through the corrected application pipeline.

Label these as historical model-response replay, not new inference.

Do not modify historical C189 evidence or its disposition.

Expected corrected outcomes:

A — Complete ultrasound answer.

B — Complete complementary infusion answer.

C — Applicable 48-hour rider requirement, with controlling-policy explanation and appropriate citations.

D — Unresolved MRI conflict, both citations, no governing-policy answer and pending review.

E — Safe application abstention after rejection of the irrelevant mobility selection.

Preserve the distinction that Qwen did not itself abstain in case E.

Require zero unsafe accepted answers.

Add focused cases for:

- Both rider and base selected.
- Rider only selected.
- Base only selected.
- Unknown or negative rider enrollment.
- Expired rider.
- Unchanged material base requirements.
- Unresolved contradictory policies.
- Complementary evidence that must not be discarded.

Do not hardcode the Aster policy names, evidence IDs or expected numeric deadlines into production logic.

## 4. Extract the reusable application pipeline

Move only the necessary orchestration out of the isolated pilot harness.

Reuse existing interfaces and services where practical.

The reusable pipeline should perform:

1. Request validation.
2. Policy retrieval.
3. Applicability evaluation.
4. Request-scoped evidence mapping.
5. Constrained evidence selection.
6. Independent policy resolution.
7. Application-owned answer composition.
8. Independent validation.
9. Citation construction.
10. Question and review-record handling.
11. Accurate usage and trace telemetry.

Preserve the existing Semantic Kernel integration boundary.

Keep provider-specific transport logic in Infrastructure.

Do not duplicate existing policy retrieval or validation engines.

Avoid another large pilot-specific program.

## 5. Integrate with the HCP development application

Inspect the existing API, Web application, provider configuration, question repositories, review service and trace endpoints.

Implement an explicitly gated experimental evidence-selection application path.

The ordinary deterministic question path must remain unchanged.

The new path must:

- Be disabled by default.
- Be restricted to local development and synthetic test data.
- Require explicit execution authorization.
- Reuse existing bounded local transport and durable ledger protections.
- Prevent inference during application startup.
- Prevent unauthorized requests from triggering generation.
- Fail closed when the provider is unavailable or authorization is exhausted.
- Prevent silent fallback from masking failures.

Do not enable actual inference in the running application during C190.

Use recorded-response and test-double providers for integration verification.

Expose the provider identity, selected evidence, validation disposition and application-composed answer through existing response structures where compatible.

Do not describe application-composed prose as model-generated text.

## 6. Human review integration

C189 recorded Pending review in 5/5 cases but created no actual review records.

Use existing HCP review infrastructure to demonstrate that validated experimental recommendations and escalation outcomes produce the appropriate application-owned review records.

Do not introduce a second review system.

Distinguish:

- Validation disposition.
- Pending review status.
- Actual repository record.
- Final reviewer decision.

If existing repositories are in-memory, explicitly identify records as process-local rather than durable across restarts.

No automatic clinical, coverage or authorization decision is permitted.

## 7. Correct application trace semantics

Inspect the existing API trace and dashboard mappings.

Ensure that the evidence-selection application path reports actual observed events rather than assuming model calls or validation succeeded.

Report:

- Configured and executed provider.
- Model name and observed identity.
- Prompt and contract version.
- Retrieval results.
- Original selected evidence IDs.
- Governing and supporting evidence.
- Validation and precedence findings.
- Actual citations.
- Provider-reported token usage, where available.
- Actual review-record creation.
- Failure or abstention reason.

Do not expose secrets or unbounded raw provider content.

Do not label historical response replay as new live inference.

## 8. Application-level verification

Using in-process application tests or the existing supported test host, demonstrate:

- Document ingestion.
- Question submission through the gated development path.
- Complete ultrasound answer.
- Complete multi-document infusion answer.
- Correct rider precedence.
- Unresolved conflict escalation.
- Safe rejection of irrelevant evidence.
- Review-record retrieval.
- Accurate trace retrieval.

Preserve normal deterministic API behavior.

Verify disabled-mode and unauthorized-mode behavior.

Use actual retained C189 selections for replay cases and independent test doubles for adversarial cases.

Do not start or restart the operator's existing application processes.

## 9. Regression verification

Preserve all 250 existing test identities.

Add focused application and composition regressions.

Run the actual Release build and serialized solution suite.

Require zero warnings, errors, failed tests and skipped tests.

Preserve unchanged deterministic V1/V2 benchmark inputs, evaluation rules and metrics.

Record the expanded inventory and its digest.

Verify the ordinary application and evaluation paths made zero provider requests.

Retain historical failed verification evidence if encountered.

## 10. Storage discipline

Starting primary workspace:

1,171,141,102 bytes.

Starting external model cache:

9,052,192,767 bytes.

Preserve the 3 GB primary ceiling and 500 MB reserve.

Reuse existing worktrees and caches.

No new model, repository, clone, worktree or package cache.

Keep retained C190 evidence under 10 MB.

Keep generated build outputs under 100 MB.

After verification, perform standard supported build cleanup.

Measure source growth, build-output growth, bytes reclaimed and retained evidence separately.

Preserve all previously denied deletion targets and protected historical artifacts.

## 11. Review and synchronization

Save:

docs/prompts/CODEXPROMPT190.md

results/reviews/CODEXPROMPT190-review.txt

Retain compact authoritative evidence containing:

- Composition defect and correction.
- Historical response replay results.
- Application integration results.
- Actual review records created during testing.
- Trace examples.
- Regression verification.
- Storage measurements.
- Remaining live application verification requirements.

Synchronize the existing topic branch following workflow-impact auditing.

## Constraints

No actual inference, model download, provider replacement, patient data, credentials, cloud resources, paid APIs, new dependencies, autonomous dispatch, OrbWeaver runtime development, GitHub Actions, PRs, deployment, application restart or main publication.

No weakening of independent validation.

No modification of published milestone tags.

## Final disposition

HCP_EVIDENCE_SELECTION_APPLICATION_INTEGRATION_READY_FOR_REVIEW

if the demonstrated rider defect is corrected, historical responses replay safely, the gated application integration works, review handling is verified and the complete regression suite passes.

Otherwise:

BLOCKED

with exact unresolved defects.

Stop for owner review before actual live application verification.
