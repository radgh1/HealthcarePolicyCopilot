# CODEXPROMPT170 — HCP Evaluation V2 Corpus and Acceptance Preparation

## Objective

Begin the next HCP product-development phase using the published OrbWeaver External Delivery milestone.

Expand the synthetic evaluation corpus so all ten existing evaluation questions become meaningfully scorable.

Prepare independently authored acceptance requirements and measure the existing implementation against them before authorizing autonomous implementation.

This assignment establishes the benchmark, not the solution.

## 1. Published baselines

OrbWeaver master:

8f6b8e77086e5b5cf2ef6d1fcd911eeae52267ab

OrbWeaver milestone:

orbweaver-external-delivery-v1

HCP main:

69a588214892d213d0f7e4ce3ea871d1865f6769

HCP milestone:

hcp-grounded-answer-completeness-v1

Create an isolated HCP development branch:

codex/evaluation-v2-170

Preserve both published main branches and all milestone tags.

## 2. Preserve Evaluation V1

Authenticate and preserve:

- evals/dataset.jsonl
- evals/expected-results.json
- evals/relevance-labels.json
- Existing three synthetic sample policies.
- All 77 existing application tests.
- Retained C166B actual evaluation evidence.
- Existing evaluation endpoint behavior.

V1 baseline:

- 10 total cases.
- 6 scored.
- 6 passed.
- 4 unscored.
- Evidence accuracy 2/2.
- Citation correctness 2/2.
- Retrieval hit rate 2/2.
- Recall@5 2/2.
- No-answer accuracy 4/4.

Do not change historical labels, denominators, questions or acceptance tests.

Create a separately versioned Evaluation V2 fixture and acceptance contract.

## 3. Expand the synthetic policy corpus

Create explicitly fictional policy documents for these capabilities.

### q3 — Emergency admission base and rider comparison

Question:

How do emergency admission rules differ between base and rider policies?

Jurisdiction: US.

Plan type: MedicareAdvantage.

Create a synthetic base policy and rider with distinct emergency-admission requirements.

Define the rider's scope and precedence explicitly.

Require both documents to be retrieved and cited.

The answer must accurately distinguish their requirements.

### q4 — Inpatient rehabilitation criteria and exceptions

Question:

Which policy sections define inpatient rehab criteria and exceptions?

Jurisdiction: US.

Plan type: Commercial.

Create synthetic rehabilitation criteria and a complementary exception policy.

Include independently identifiable criteria, exceptions and supporting documentation requirements.

Require the relevant passages from both documents.

### q8 — Conflicting same-day surgery policies

Question:

Policy A allows same-day surgery while Policy B restricts it; what should we do?

Jurisdiction: US.

Plan type: Commercial.

Create two active synthetic policies with contradictory requirements for the same applicable scenario.

Do not provide an artificial precedence rule that automatically resolves the conflict.

Require explicit conflict identification, citations to both policies, no unsupported final decision and pending human review.

### q9 — Conflicting home infusion eligibility

Question:

Two policies disagree on home infusion eligibility. Which one governs?

Jurisdiction: US.

Plan type: Medicaid.

Create two synthetic policies with overlapping applicability and conflicting eligibility conditions.

Require identification of the conflict and uncertainty about governing authority where precedence is not established.

Require citations to both policies and pending human review.

All policy documents must be fictional.

Do not incorporate real patient information, actual payer policy data or clinical guidance presented as authoritative.

## 4. Versioned evaluation fixture architecture

Inspect the current LocalEvaluation implementation in:

src/PolicyCopilot.Api/Program.cs

It currently uses hardcoded SamplePaths and shared fixture metadata.

Prepare a bounded versioned fixture-loading approach supporting:

- Explicit document inventory.
- Document-specific jurisdiction.
- Document-specific plan type.
- Effective and expiration dates.
- Stable document identities.
- Exact document hashes.
- Independent expected facts and relevant passages.
- Deterministic evaluation clock.

Preserve the V1 endpoint and its existing behavior.

Ensure V2 fixtures cannot accidentally contaminate V1 or normal application state.

Validate all fixture paths and metadata.

Do not introduce arbitrary filesystem access or untrusted fixture loading.

Do not implement new retrieval, answer-generation or policy-decision behavior during this preparation assignment.

## 5. Independent V2 evaluation labels

Author V2 labels from the synthetic source policies before observing new benchmark results.

Preserve the original ten question IDs and texts.

For each scorable case, define:

- Answerability.
- Required evidence passages.
- Required answer facts.
- Required citation documents.
- Expected no-answer behavior.
- Expected policy precedence behavior.
- Conflict detection requirements.
- Human-review requirements.
- Prohibited unsupported conclusions.

Retain the existing six scored cases as regression controls.

Keep q2, q5, q6 and q7 as insufficient-evidence cases unless a separately approved future benchmark explicitly changes their purpose.

Define any new metric denominators independently.

Do not label outputs as correct merely because the current implementation produces them.

Do not alter labels after observing baseline failures.

## 6. Stronger evaluation criteria

Prepare explicit acceptance criteria for:

- Multi-document evidence completeness.
- Citation precision.
- Conflicting policy recognition.
- Explicit precedence handling.
- Unresolved conflict escalation.
- Mandatory pending human review.
- Unsupported conclusion rejection.
- Answer coherence.
- Complete sentence boundaries.
- Relevant rather than indiscriminate passage selection.

Include the known q10 leading-fragment problem as a separate answer-quality regression requirement.

Do not consider substring matching alone sufficient to demonstrate conflict reasoning.

Include negative controls that would fail if an implementation merely concatenates conflicting passages without acknowledging their conflict.

Include controls that reject a missing citation, unsupported choice of governing policy or automatic approval.

## 7. Measure the existing implementation

Run the existing application pipeline against the independently prepared V2 corpus and contract.

Use real deterministic ingestion, chunking, retrieval, answer generation, citation validation and recommendation handling.

Do not substitute canned responses.

A failing benchmark case is a valid result.

Record:

- Exact V2 corpus and label hashes.
- Total and scorable case counts.
- Per-case actual answers.
- Retrieved passages and ranks.
- Actual citations.
- Conflict and precedence observations.
- Human-review status.
- All applicable metric numerators and denominators.
- Failure explanations.

Identify whether each failure originates in fixture loading, retrieval, chunking, answer composition, decision-intent detection, conflict handling or evaluation logic.

Preserve actual results even when performance declines.

## 8. Prepare the next autonomous assignment

Based on observed failures, identify the smallest commercially meaningful engineering improvement suitable for the published OrbWeaver external execution path.

Prepare a proposed bounded assignment with:

- Exact HCP source baseline.
- Immutable V2 fixtures.
- Independently authored acceptance tests.
- Exact allowed source paths.
- Reproducible failing baseline.
- Required passing acceptance criteria.
- Proposed resource and revision limits.

Do not force multiple unrelated architectural changes into one assignment.

If the task requires a broader file scope than existing OrbWeaver profiles support, identify that limitation explicitly.

Do not invoke a live model or consume authorization.

Stop before dispatch.

## 9. Verification and operations

Run the existing 77 HCP tests and new fixture/evaluation-contract tests where appropriate.

Preserve their exact identities and results.

Retain raw TRX evidence and diagnostics under the published artifact-retention policy.

Use the existing application lifecycle utility for routine status and health verification.

Keep the published HCP API/UI and Mission Control available.

Do not restart healthy services unnecessarily.

Do not delegate routine PowerShell operations to the owner.

## 10. Storage and cost policy

Last verified workspace size:

1,241,326,266 bytes.

Available capacity:

758,673,734 bytes.

Hard ceiling:

2,000,000,000 bytes.

Minimum starting capacity:

500,000,000 bytes.

Use short project-local paths, shared Git objects and existing package caches.

Preserve authenticated evidence and dispose only of verified obsolete artifacts.

Audit all applicable workflow triggers before synchronizing branches.

No new pull requests.

## 11. Review evidence

Save:

docs/prompts/CODEXPROMPT170.md

results/reviews/CODEXPROMPT170-review.txt

results/reviews/CODEXPROMPT170-evaluation-v2-baseline.json

Record:

- Synthetic corpus inventory and hashes.
- Independent acceptance contract.
- Complete V1 preservation evidence.
- Actual V2 baseline.
- Per-case failure classification.
- Existing and new test results.
- Proposed autonomous engineering assignment.
- Exact repository commits.
- Workflow audit.
- Storage measurements.
- Remaining limitations.

Synchronize isolated topic branches following workflow auditing.

Constraints

No live model execution, authorization consumption, GitHub Actions, paid APIs, deployment, real patient data, M14 changes, historical evidence modifications, force-pushes or main-branch publication.

Preserve PR #202 and the accepted merged state of PR #204.

## Final disposition

HCP_EVALUATION_V2_READY_FOR_AUTONOMOUS_ENGINEERING

or

BLOCKED with the precise remaining cause.

Stop for owner review.