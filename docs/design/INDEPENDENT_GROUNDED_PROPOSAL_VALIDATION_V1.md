# Independent Grounded Proposal Validation v1

## Purpose and boundary

`GroundedAnswerProposal` remains an untrusted, provider-independent proposal. `IGroundedAnswerProposalValidator` adds an application-layer acceptance boundary for offline engineering and future integration work. The validator is not registered in the normal question pipeline, does not replace `ILanguageModelService`, and does not change the Semantic Kernel endpoint's fail-closed behavior.

The proposal parser establishes structure, evidence-ID membership, and quotation presence. This validator separately checks request scope, active policy metadata, bounded question relevance, selected evidence, and applicable relationships. It never treats the proposal's answer prose, applicability labels, missing-information text, conflict labels, or precedence claims as evidence.

## Supported checks

- **Applicability:** each supplied chunk is independently reported as applicable, inapplicable, or unknown using the evaluation date, jurisdiction, and plan. Future or expired evidence and mismatched jurisdiction or plan are rejected. Missing effective date, jurisdiction, or plan remains unknown.
- **Question scope:** a cited chunk must share at least two specific question tokens when at least two are available, or the one available token. Generic request and policy words do not count. This is a bounded topic guard, not semantic entailment.
- **Claim support:** a claim is supported only when it reproduces the complete substantive text of one cited chunk after whitespace normalization and removal of the document-title and applicability-metadata lines. The cited quotation must contain that complete passage and must occur in the original chunk. Material numbers, units, modality, negation, conditions, exceptions, and exclusions therefore remain intact. A single added or removed `not`/`never` is identified as a contradiction; other transformations are not inferred.
- **Evidence completeness:** claims that omit a relationship-detected applicable exception, modification, documentation requirement, or supplement are rejected. When multiple retrieved chunks belong to one policy document, the validator abstains because it cannot establish document completeness from a partial chunk set.
- **Conflict and precedence:** conflict checks use all active applicable request evidence, not only model-selected references. Existing `PolicyEvidence` and `PolicyEvidenceRelationshipResolver` detectors identify supported direct or referenced conflicts and explicit supersedence. Unresolved conflict returns its evidence and citations with `ReviewStatus.Pending`. Conditional supersedence or modification for a member-outcome question requires an explicitly supplied matching enrollment fact. Missing or contradictory facts remain unknown; explicit non-enrollment does not select the rider.
- **Answer composition:** accepted factual text is copied only from individually supported claims. `ProposedAnswer` and advisory fields are discarded. Citations are constructed from validated request chunks; explicit precedence includes both the superseding and superseded passages as relationship context. Every result remains pending human review, including a supported extractive answer or abstention.

## Intentionally unsupported

This implementation does not determine general semantic entailment, arbitrary paraphrase equivalence, clinical meaning, policy relevance beyond its lexical topic guard, document completeness beyond retrieved chunks, or correctness of relationship patterns beyond the existing deterministic detectors. It does not claim that an extractive passage answers the question in a complete way. Unknown or unsupported cases abstain. Prompt-injection screening recognizes a small fixed set of instruction-like strings; retrieved content remains untrusted data and is never executed or sent to tools.

The accepted answer is an application-composed summary of exact policy passages, not a final coverage, care, or authorization decision. `ReviewStatus.Pending` cannot be waived by proposal fields.

## Offline path and tests

The unit tests exercise the actual C183 Semantic Kernel prompt builder and structured parser using `IOfflineSyntheticChatCompletionService`, then pass parsed proposals to the independent validator. The client is a deterministic test double, live inference is disabled, and no connector, credential loader, or network completion is configured. Separate validator tests cover supported extraction, multi-document claims, parser-valid semantic rejection, numeric/unit/modality changes, negation, omitted exceptions and exclusions, date and scope failures, missing enrollment, explicit precedence, conflict omission, model-invented precedence, compatible evidence, abstention, unsupported prose and auxiliary fields, missing evidence IDs, question-scope mismatch, multi-chunk incompleteness, and prompt-injection-like content.

Synthetic test documents use names and wording separate from the frozen V1/V2 fixtures. The tests do not alter fixtures, acceptance tests, scoring rules, or thresholds. A retained TRX test output records one accepted extractive proposal, one C183-parser-valid proposal rejected by C184, and one uncertain conditional proposal with their evidence and results.

## Remaining work before connector or user-facing integration

An owner-authorized future assignment must select and validate a real connector configuration, define credential sourcing without exposing values, authorize any live inference, and keep evaluation execution isolated. Before a normal application path can consume generated proposals, the application must establish retrieval completeness and query-answer alignment, test broader policy and relationship coverage, and integrate this validator without allowing unvalidated prose or any final decision to escape. Comparative LLM evaluation requires separate authorization and must not be presented as deterministic product evaluation.
