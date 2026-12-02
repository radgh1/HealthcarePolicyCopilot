# CODEXPROMPT179 — HCP Relationship-Aware Multi-Document Reasoning

## Objective

Implement relationship-aware evidence selection and grounded multi-document reasoning in HealthcarePolicyCopilot.

Resolve the remaining V2 benchmark failures without weakening existing evidence, applicability, citation, abstention or human-review safeguards.

Continue supervised Codex engineering. OrbWeaver autonomous runtime development remains suspended.

## 1. Published baseline

Repository:

radgh1/HealthcarePolicyCopilot

Published main:

3875b99cb4c548ca0900447f13c90158a85478ba

Published milestone:

hcp-policy-conflict-escalation-v1

Existing topic branch:

codex/conflict-controls-171

Current synchronized topic tip:

507b2a32a38da29290ea1e7b3e8b005c67f5fefd

Reuse the existing HCP engineering workspace at OrbWeaver/.worktrees/h171.

Preserve the publication record and all four published HCP milestone tags.

Current baseline:

- Release build: zero warnings and errors.
- Solution tests: 104/104.
- V1: 6/6.
- V2: 8/10.
- Historical 96-test inventory preserved.
- Expanded 104-test inventory SHA-256: 4eb0c2224f6f8776d7d538b3497ab057a220085897398df4d95ff2f9b558d454.

## 2. Reproduce and diagnose the remaining failures

Use the actual retained C177 evaluation responses and unchanged V2 benchmark.

Q3 compares emergency admission base and rider policies.

Both relevant documents are retrieved:

- Rider score approximately 0.964.
- Base policy score approximately 0.961.

Q4 combines inpatient rehabilitation criteria, exceptions and supporting documentation.

The relevant documents are retrieved:

- Exceptions and documentation score approximately 0.951.
- Criteria score approximately 0.947.

Three unrelated documents score approximately 0.778.

The current minimum relevance threshold is 2.0.

Determine how the retrieval scoring scale, evidence-selection logic and answer sufficiency gate interact.

Distinguish document retrieval from answer-stage evidence rejection.

Do not globally lower the minimum relevance threshold.

## 3. Lightweight policy relationship model

Introduce the smallest useful typed representation of relationships between retrieved policy evidence.

Consider:

- Contradicts.
- Supersedes.
- Modifies.
- Supplements.
- DefinesException.
- RequiresDocumentation.

Represent applicable scope and supporting evidence for each recognized relationship.

Relationships must be grounded in actual policy content and metadata, not inferred solely from document titles or retrieval proximity.

A relationship record should identify its source evidence, target evidence, relationship type, applicability constraints and supporting text or passage references.

Prefer existing domain and application abstractions.

Do not introduce a graph database, external ontology platform, new service, generalized knowledge-graph infrastructure or paid dependency.

Inspect the existing architecture before deciding where the minimal relationship logic belongs.

Document the actual design and changed source paths.

## 4. Relationship-aware evidence selection

Implement a narrowly controlled evidence-selection path for questions requiring multiple related documents.

Require meaningful question-to-policy grounding and supported relationships between selected documents.

Allow related below-threshold evidence only when justified by the relationship and applicability checks.

Preserve the existing ordinary single-document relevance behavior.

Exclude unrelated evidence that shares only generic terminology.

Validate effective dates, expiration dates, jurisdiction, plan type and service scope.

Do not introduce blanket top-K acceptance, global threshold reduction or arbitrary score inflation.

Do not force every multi-document question to return an answer.

Abstain when the necessary evidence or relationship cannot be established.

## 5. Conditional precedence and rider reasoning

Support a general base-policy and scoped-rider relationship.

When a rider explicitly modifies a base requirement:

- Identify the original requirement.
- Identify the modified requirement.
- Explain the exact applicability condition.
- Preserve unchanged base requirements.
- Preserve relevant exceptions.
- Cite both supporting policies.

Never assume a member satisfies a rider enrollment or eligibility condition when that fact is not available.

Distinguish conditional precedence from unresolved conflict.

If multiple applicable policies genuinely disagree and authority is unresolved, retain mandatory pending human review.

## 6. Complementary policy reasoning

Support general relationships between eligibility criteria, exceptions, exclusions and required documentation.

Combine complementary evidence when the documents concern the same applicable policy subject.

Preserve material conditions rather than simply concatenate unrelated passages.

Ensure every stated requirement is supported by its actual cited evidence.

Exclude unrelated policies even when they contain similar generic language.

Do not interpret an exception as unconditional eligibility.

## 7. Independent regression tests

Preserve all 104 existing test identities.

Add independently meaningful regression cases covering:

- Scoped base-policy and rider precedence.
- Rider applicability unknown.
- Rider outside the applicable plan or jurisdiction.
- Expired rider.
- Missing base-policy evidence.
- Complementary criteria and exceptions.
- Supporting documentation requirements.
- Irrelevant policy with a similar title or shared terminology.
- Related documents that do not establish precedence.
- Genuine unresolved conflict and pending review.
- Insufficient evidence requiring abstention.
- Citation correspondence to actual selected evidence.

Use differently named synthetic policies and alternative wording to demonstrate generalization beyond q3 and q4.

Avoid benchmark-specific implementation branches.

Where feasible, reproduce the new regression failures before implementing the correction.

Do not modify existing independent acceptance tests, evaluation fixtures, scoring rules or historical inventories.

A narrowly necessary stale diagnostic-label assertion update is permitted only if documented separately and demonstrated not to weaken acceptance criteria.

## 8. Actual verification and evaluation

Run the real Release build and complete solution test suite.

Require:

- Zero warnings and errors.
- Zero failed or skipped tests.
- Preservation of the original 96 and subsequent 104 test identities.
- A separately recorded expanded test inventory and SHA-256 digest.

Execute the unchanged V1 and V2 evaluation pipelines using the actual candidate.

Target results:

V1:
- Overall scored cases: 6/6.
- No-answer accuracy: 4/4.

V2:
- Overall cases: 10/10.
- Evidence accuracy: 6/6.
- Citation correctness: 6/6.
- Citation coverage: 10/10.
- Explicit precedence handling: 3/3.
- Multi-document evidence completeness: 4/4.
- Conflict recognition: 2/2.
- Unresolved conflict escalation: 2/2.
- Mandatory human review: 3/3.
- Unsupported-conclusion rejection: 5/5.
- No-answer accuracy: 4/4.
- Retrieval hit rate: 6/6.
- Recall@5: 11/11.
- Q10 leading-fragment regression: 1/1.

Citation precision must remain 100%; report its actual numerator and denominator.

Report actual relevant-passage precision, latency and remaining limitations without manipulating denominators.

Retain complete evaluation responses, authenticated TRX evidence and production source hashes.

If the targets are not achieved safely, report the actual results and remaining defects rather than weakening safeguards.

## 9. Workspace and resource discipline

Accepted aggregate consolidation baseline:

1,509,029,607 bytes.

Current aggregate:

1,583,956,037 bytes.

Use existing workspaces only.

No new sibling directories, redundant clones or development worktrees.

Reuse the existing evaluation capture approach where appropriate.

Use minimal temporary fixtures.

Remove reviewed disposable harness environments and generated bin/obj directories at closeout.

Do not retry previously denied C175 deletions.

Keep ad hoc terminal outputs that are not intended for source control in results/chatgpt.

Retain required prompts, reviews and essential verification evidence in their approved locations.

Measure primary and aggregate storage before and after execution.

Preserve the 3 GB primary ceiling and 500 MB reserve.

## 10. Review and synchronization

Save:

docs/prompts/CODEXPROMPT179.md

results/reviews/CODEXPROMPT179-review.txt

Report:

- Root causes of q3/q4 failures.
- Relationship representation and evidence-selection design.
- Production source changes.
- Generalization tests.
- Historical and expanded test inventories.
- Actual evaluation results.
- Citation and applicability safeguards.
- Storage changes.
- Retained artifact inventory.
- Remaining limitations.

Synchronize the existing topic branch after workflow-impact auditing.

## Constraints

No OrbWeaver runtime development, autonomous dispatch, new Stage A12 authorization, live provider calls, paid APIs, real patient data, GitHub Actions, new PRs, deployments, application restarts or main publication.

No automatic final authorization or clinical decisions.

## Final disposition

HCP_MULTIDOCUMENT_REASONING_READY_FOR_OWNER_REVIEW

or

REVISE with the exact remaining deficiencies.

Stop for owner review before publication.