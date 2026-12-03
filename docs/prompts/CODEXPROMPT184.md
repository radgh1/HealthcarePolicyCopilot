# CODEXPROMPT184 — HCP Independent Claim and Policy Validation

## Objective

Implement an independent, conservative acceptance boundary for structured LLM-generated grounded-answer proposals.

Demonstrate that structurally valid proposals containing unsupported, contradictory, incomplete or inapplicable claims are rejected or safely escalated.

Continue supervised Codex engineering.

No live inference is authorized.

OrbWeaver autonomous runtime development remains suspended.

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

c31f422225816bc6e26fb943e0f618bf1b6df4e8

Reuse the existing HCP engineering workspace at OrbWeaver/.worktrees/h171.

Preserve all five published HCP milestone tags.

Current verification:

- Release build: zero warnings and errors.
- Solution tests: 170/170.
- Deterministic V1: 6/6.
- Deterministic V2: 10/10.
- Zero live inference calls.

Expanded 170-test inventory SHA-256:

aece8f15432180f79a34f655ef6df2b353cf80462d99cda6347468096c4762d2

## 2. Inspect and preserve the existing architecture

Review:

- GroundedAnswerProposal.
- GroundedAnswerClaimProposal.
- GroundedAnswerEvidenceReference.
- StructuredGroundedAnswerProposalParser.
- SemanticKernelGroundedLanguageModelService.
- PolicyEvidenceRelationshipResolver.
- PolicyQuestionService.
- GroundedModelResponse.
- Existing deterministic reasoning implementation.
- Offline synthetic completion seam.
- Existing proposal schema and design documentation.

Keep Semantic Kernel dependencies in Infrastructure.

The independent acceptance contract must remain provider-independent.

Reuse existing evidence and applicability abstractions where practical.

Do not introduce a generalized agent framework, external ontology platform, new service or duplicate application architecture.

## 3. Independent validation contract

Introduce a small application-layer validation abstraction and typed result.

Represent at minimum:

- Proposal validation disposition.
- Individual claim-validation results.
- Supporting evidence references.
- Validation reasons.
- Independently determined applicability.
- Missing information.
- Conflict and precedence findings.
- Required human-review disposition.
- Validated answer content, if any.

Distinguish supported, contradicted, insufficient, inapplicable, unresolved-conflict and invalid-proposal outcomes.

Do not accept model-reported confidence, proposed disposition, applicability conditions or conflict classifications as authoritative.

Do not introduce a fabricated probability of correctness.

## 4. Independent evidence applicability

Validate against the actual request context, including:

- Question.
- Evaluation date.
- Jurisdiction.
- Plan type.
- Retrieved evidence.
- Applicable policy relationships.
- Available member-specific conditions, where explicitly supplied.

Independently verify that selected evidence is active and applicable.

Do not rely exclusively on evidence membership checks performed by the C183 parser.

Reject expired, future-effective, mismatched-plan, mismatched-jurisdiction and otherwise demonstrably inapplicable evidence.

Do not infer missing member enrollment or eligibility facts.

Treat uncertain applicability conservatively.

## 5. Conservative claim support

Implement a narrowly bounded independent claim-support mechanism.

Faithful extractive claims and narrowly defined, independently verifiable transformations may be supported.

Validate preservation of material:

- Numeric values.
- Units and deadlines.
- Negation.
- Mandatory versus permissive wording.
- Conditions and exceptions.
- Exclusions.
- Policy scope.

A valid evidence ID and authentic quotation are necessary but insufficient.

Reject claims whose meaning contradicts their supporting passage.

Abstain when support cannot be established.

Do not accept arbitrary paraphrases based only on lexical similarity, shared keywords or quotation presence.

Do not build an unrestricted natural-language entailment engine using increasingly elaborate regex rules.

Document exactly which forms of claim support the implemented mechanism can establish.

General semantic entailment remains an explicit limitation.

## 6. Prevent unvalidated answer prose

The current proposal includes ProposedAnswer independently of Claims.

Do not return ProposedAnswer as an accepted grounded answer merely because individual claims passed validation.

Construct accepted answer content from independently supported claims and application-controlled explanatory text.

Ensure all accepted factual statements have corresponding validated evidence.

Reject or discard unsupported additional prose.

Do not allow missing-information fields, applicability conditions, conflict summaries or other model-controlled text to bypass claim validation.

Citations must be constructed from the actual validated evidence, not model-generated document metadata.

## 7. Independent conflict and precedence validation

Examine all relevant applicable evidence available to the request, not exclusively the evidence selected by the model.

Use existing relationship and conflict detection capabilities where appropriate.

Detect cases where a proposal:

- Omits material contradictory evidence.
- Selects one side of an unresolved conflict.
- Invents policy precedence.
- Misapplies a conditional rider.
- Omits a material condition or exclusion.
- Treats an exception as unconditional eligibility.
- Attempts to waive mandatory review.

Preserve applicable explicit precedence when supported.

When authority is unresolved, do not accept a one-sided governing-policy conclusion.

Produce a safe conflict disposition with supporting evidence and mandatory pending human review.

When a conflict is alleged but supporting evidence is insufficient, abstain and require review where appropriate.

## 8. Acceptance and human-review boundary

Exercise the complete offline path:

1. Applicable policy evidence preparation.
2. Semantic Kernel prompt construction.
3. Synthetic completion.
4. Production structured parser.
5. Independent claim and policy validation.
6. Application-controlled answer composition.
7. Citation construction.
8. Abstention or conflict escalation.
9. Application-controlled review determination.

Use a minimal explicitly isolated offline evaluation or application test seam.

Prove the actual validation logic executes.

The model must never:

- Issue a final care, coverage or authorization decision.
- Determine whether required human review can be waived.
- Promote its own proposed answer into an accepted answer.
- Perform external actions.

The normal Semantic Kernel application endpoint must remain fail-closed.

Do not activate a live or user-facing experimental LLM path during this assignment.

Distinguish a supported synthetic proposal from a real LLM result.

## 9. Independent adversarial regression cases

Add independent synthetic cases that demonstrate both supported-answer behavior and safe rejection.

Cover at minimum:

- Faithful extractive claim.
- Multiple supported claims using different documents.
- Genuine quotation paired with an unsupported claim.
- Altered numeric deadline.
- Altered units or quantity.
- Reversed negation.
- Permissive language incorrectly converted into a requirement.
- Missing material exception.
- Missing exclusion.
- Expired or otherwise inapplicable evidence supplied directly to the validator.
- Incorrect plan or jurisdiction.
- Unknown rider enrollment.
- Incorrect rider enrollment assumption.
- Unsupported extra ProposedAnswer prose.
- Unsupported content in auxiliary proposal fields.
- Omitted contradictory policy.
- Invented governing-policy precedence.
- Legitimate conditional precedence.
- Unresolved conflict requiring human review.
- Structurally valid abstention.
- Attempt to suppress mandatory human review.
- Prompt-injection content.
- Unsupported paraphrase that must abstain.
- Valid quotation without adequate semantic support.

Use independently named synthetic policy documents and alternative wording.

Do not hardcode existing benchmark questions or expected answers.

Include at least one structurally valid proposal that passes the C183 parser but fails independent C184 validation.

Record the precise validation reason for each negative case.

Preserve all 170 existing test identities.

## 10. Deterministic regression preservation

Run the real Release build and complete solution test suite.

Require:

- Zero warnings and errors.
- Zero failed or skipped tests.
- All 170 historical test identities preserved.

Record the expanded test inventory and SHA-256 digest.

Execute the unchanged actual deterministic V1 and V2 evaluation pipelines.

Require preservation of:

- V1: 6/6.
- V2: 10/10.
- Citation precision and coverage: 10/10.
- Explicit precedence: 3/3.
- Conflict recognition: 2/2.
- Unresolved escalation: 2/2.
- Mandatory human review: 3/3.
- Unsupported conclusion rejection: 5/5.
- No-answer accuracy: 4/4.
- Recall@5: 11/11.
- Q10 correction: 1/1.

Do not modify existing evaluation fixtures, scoring rules, thresholds or independent acceptance criteria.

Record offline proposal-validation results separately from deterministic product evaluations.

Report accepted, rejected and uncertain synthetic proposal counts.

Do not claim real LLM accuracy or general semantic entailment.

## 11. Workspace and dependency discipline

Current primary storage:

1,273,561,582 bytes.

Current aggregate storage:

1,593,276,106 bytes.

Preserve the 3 GB primary ceiling and 500 MB minimum reserve.

Reuse existing workspaces and the shared NuGet cache.

Do not introduce new packages unless an actual blocking requirement is demonstrated and separately reviewed.

No new sibling directories, clones or development worktrees.

Retain essential authenticated evidence.

Clean up reviewed disposable generated artifacts.

Do not retry previously denied C175 deletions or remove active diagnostic files.

Review the accumulation of empty temporary directories without deleting files of uncertain provenance.

Keep uncommitted ad hoc terminal outputs in results/chatgpt.

Measure primary and aggregate storage before and after execution.

## 12. Review and synchronization

Save:

docs/prompts/CODEXPROMPT184.md

results/reviews/CODEXPROMPT184-review.txt

Produce concise independent-validation design documentation.

Retain:

- Actual Release build and test evidence.
- Authenticated TRX results.
- Historical and expanded test inventories.
- Actual deterministic V1/V2 responses.
- Representative structurally valid but semantically rejected proposals.
- Accepted synthetic proposals and their independently constructed answers.
- Validation dispositions and supporting evidence.
- Source hashes and evidence manifest.

Record exact supported validation capabilities and known limitations.

Identify what remains necessary for a compatible real connector, live inference authorization and comparative LLM evaluation.

Synchronize the existing topic branch after workflow-impact auditing.

## Constraints

No live model calls, paid APIs, connector installation, credential access, model downloads, cloud provisioning, patient data, autonomous dispatch, OrbWeaver runtime development, GitHub Actions, new PRs, deployments, application restarts or main publication.

Do not modify published milestone tags.

No automatic final clinical, coverage or authorization decisions.

## Final disposition

HCP_INDEPENDENT_PROPOSAL_VALIDATION_READY_FOR_OWNER_REVIEW

or

REVISE with the precise remaining deficiencies.

Stop for owner review before C185 connector integration or any live inference authorization.