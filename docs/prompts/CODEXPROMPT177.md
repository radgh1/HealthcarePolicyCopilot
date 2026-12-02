# CODEXPROMPT177 — HCP Citation and Conflict Escalation Integrity

## Objective

Perform a narrowly scoped supervised engineering correction before publishing the HCP conflict-escalation milestone.

Do not expand OrbWeaver infrastructure or initiate autonomous execution.

## Baseline

Repository: radgh1/HealthcarePolicyCopilot

Existing branch: codex/conflict-controls-171

Starting commit: de5bc3a92df118c306cfb2aff078b78e12b70b00

Reuse the existing .worktrees/h171 workspace.

Current verification:

- Release build: zero warnings and errors.
- Solution tests: 96/96.
- V1: 6/6.
- V2: 8/10.

## 1. Correct citation index integrity

In DeterministicGroundedLanguageModelService.cs, conflict pair indexes are derived from conflictPassages, but citation IDs are selected from the original results collection.

Confirm and reproduce this issue.

Use the corresponding conflictHits collection when constructing citation IDs.

Add a regression test demonstrating correct citation mapping when filtered evidence indexes differ from the original retrieval indexes.

Ensure every cited document corresponds to the actual evidence used in the conflict explanation.

## 2. Ensure consistent mandatory human review

The deterministic language model detects conflicts through FindConflict and FindReferencedConflict.

PolicyQuestionService currently determines unresolved conflict escalation through FindConflict alone.

Review and reconcile these detection paths.

Ensure that every recognized unresolved conflict triggers a pending human review independently of decision-intent keywords.

Ensure that a reported disagreement with insufficient supporting evidence is handled safely.

Add regression tests for:

- Direct contradiction.
- Referenced same-scope contradiction.
- Conflict questions without decision-intent keywords.
- One-sided conflict evidence.
- Compatible policies.
- Explicit applicable precedence.
- Irrelevant or mismatched policy scope.

Do not weaken abstention, applicability or human-review requirements.

Prefer minimal corrections using the existing architecture.

## 3. Review the diagnostic test modification

Inspect the C176 change to EvaluationV2FixtureContractTests.

Confirm that it updates stale diagnostic-label expectations only.

Demonstrate that no scoring rules, acceptance thresholds, fixture content or independent acceptance requirements were weakened.

Preserve the existing 96 authenticated test identities.

Additional regression tests are explicitly permitted for this supervised assignment. Report the original 96-test inventory separately from the expanded inventory and its new digest.

Do not overwrite historical inventory evidence.

## 4. Verification

Run the real Release build and complete solution test suite.

Require zero warnings, errors, failed tests or skipped tests.

Execute the unchanged actual V1 and V2 evaluation pipelines.

Preserve at minimum:

- V1: 6/6.
- V2: 8/10.
- Conflict recognition: 2/2.
- Unresolved conflict escalation: 2/2.
- Mandatory human review: 3/3.
- No-answer accuracy: 4/4.
- Citation precision: 6/6.
- Recall@5: 11/11.
- Q10 fragment correction: 1/1.

Retain actual evaluation responses and authenticated TRX evidence.

## 5. Scope exclusions

Do not attempt q3/q4 multi-document evidence-selection improvements yet.

Do not lower the global relevance threshold.

Do not hardcode benchmark questions, policy titles, case identities or expected answers.

Do not modify the independent acceptance tests.

No automatic final authorization or care decisions.

No OrbWeaver runtime changes.

## 6. Workspace discipline

Use existing workspaces.

No new sibling directories, redundant clones or development worktrees.

Use minimal temporary fixtures and remove disposable generated artifacts at closeout.

Do not retry the eight previously denied C175 deletions.

Measure aggregate and primary storage before and after execution.

Preserve the 3 GB ceiling and 500 MB reserve.

## 7. Review and synchronization

Save:

docs/prompts/CODEXPROMPT177.md

results/reviews/CODEXPROMPT177-review.txt

Synchronize the existing HCP topic branch following workflow-impact auditing.

No new PR, GitHub Actions, paid API, deployment or main publication.

Report actual regression results, source changes, evidence integrity, storage changes and remaining limitations.

Final disposition:

HCP_CONFLICT_MILESTONE_READY_FOR_PUBLICATION

or BLOCKED with a precise explanation.

Stop for owner review.