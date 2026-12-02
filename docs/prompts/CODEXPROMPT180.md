# CODEXPROMPT180 — HCP Multi-Document Evidence Integrity

## Objective

Perform a narrowly scoped supervised engineering correction to the C179 multi-document reasoning candidate before milestone publication.

Do not expand the architecture or resume OrbWeaver autonomous runtime development.

## Baseline

Repository: radgh1/HealthcarePolicyCopilot

Existing branch: codex/conflict-controls-171

Approved review starting commit:

a0e69808754806eca69d1316267836f5316ea6ef

Published main:

3875b99cb4c548ca0900447f13c90158a85478ba

Reuse the existing .worktrees/h171 workspace.

Current verification:

- Release build: zero warnings and errors.
- Solution tests: 119/119.
- V1: 6/6.
- V2: 10/10.
- Citation precision and coverage: 10/10.
- Explicit precedence: 3/3.

Preserve all existing milestones.

## 1. Material exclusion completeness

The retained C179 q4 response omits the retrieved policy's exclusion for services safely available at a lower-intensity setting or without measurable functional goals.

Inspect PolicyEvidenceRelationshipResolver.cs.

The ExclusionEffect regex recognizes "remain excluded", "remains excluded", "are excluded" and "is excluded", but not equivalent negative eligibility language.

Reproduce the omission using the unchanged benchmark response and independent differently named synthetic policies.

Correct the evidence selection and composition so material exclusions remain attached to their applicable criteria and exceptions.

Cover common negative eligibility, coverage, authorization and exclusion formulations.

Do not indiscriminately append unrelated negative statements.

Do not convert conditional exceptions into unconditional eligibility.

Add regression tests that assert the actual exclusion facts, not merely the presence of a particular phrase.

Demonstrate that the actual q4 response now includes the previously omitted exclusion.

## 2. Conditional rider applicability

Inspect HasUnknownMemberCondition in PolicyEvidenceRelationshipResolver.cs.

The current enrollment regex may treat negated, interrogative, uncertain or unrelated enrollment wording as sufficient enrollment information.

Reproduce the actual behavior before correction.

Distinguish:

- Explicit applicable rider enrollment.
- Explicit non-enrollment.
- Unknown enrollment.
- Uncertain or hypothetical enrollment.
- Enrollment in an unrelated rider.
- A question asking whether enrollment exists.

Do not infer member-specific applicability from a keyword match.

Prefer conservative abstention or a conditional explanation when applicability is uncertain.

Preserve mandatory pending human review for decision-related requests.

Add independent regression coverage for these conditions.

## 3. Focused safety consistency check

Confirm that question-scoped conflict handling remains consistent between the deterministic language model and PolicyQuestionService.

In particular, test whether an unrelated retrieved document containing explicit disagreement language can incorrectly suppress a supported answer.

Preserve genuine unresolved-conflict escalation and one-sided disagreement abstention.

Correct a demonstrated inconsistency only if necessary.

Do not perform a broader architectural refactor.

## 4. Verification

Preserve all 119 existing test identities.

Historical inventory digests must remain unchanged.

C179 inventory SHA-256:

b67582f9dcff3dda66d4fb88c9026bdd8fcd7b994c10a1c772a04ed06d302b90

Additional independent regression tests are authorized.

Run the real Release build and full solution suite.

Require zero warnings, errors, failures or skipped tests.

Execute the unchanged actual V1 and V2 evaluation pipelines.

Require preservation of:

- V1: 6/6.
- V2: 10/10.
- Citation precision: 10/10.
- Citation coverage: 10/10.
- Explicit precedence: 3/3.
- Conflict recognition: 2/2.
- Unresolved escalation: 2/2.
- Mandatory human review: 3/3.
- No-answer accuracy: 4/4.
- Recall@5: 11/11.
- Q10 correction: 1/1.

In addition to benchmark scores, explicitly verify the previously omitted q4 exclusion and the new rider applicability cases.

Do not modify evaluation fixtures, scoring rules, thresholds or existing independent acceptance criteria.

Retain actual responses, source hashes, authenticated TRX results and the expanded test inventory.

## 5. Workspace discipline

Current aggregate storage:

1,586,498,862 bytes.

Reuse existing workspaces.

No new sibling directories, development worktrees, redundant clones or external infrastructure.

Use minimal fixtures and clean up generated build and evaluation outputs.

Do not retry previously denied C175 scratch-directory deletions.

Preserve the 3 GB primary ceiling and 500 MB reserve.

Measure primary and aggregate storage before and after execution.

## 6. Review and synchronization

Save:

docs/prompts/CODEXPROMPT180.md

results/reviews/CODEXPROMPT180-review.txt

Record precise defects, reproduction evidence, corrections, tests, actual evaluation results, storage changes and remaining limitations.

Synchronize the existing HCP topic branch following workflow-impact auditing.

## Constraints

No autonomous dispatch, Stage A12 authorization, OrbWeaver runtime development, live provider calls, paid APIs, real patient data, GitHub Actions, new PR, deployment, application restart or main publication.

No benchmark-specific hardcoding or automatic final clinical or authorization decisions.

## Final disposition

HCP_MULTIDOCUMENT_MILESTONE_READY_FOR_PUBLICATION

or

REVISE with the exact remaining defects.

Stop for owner review.