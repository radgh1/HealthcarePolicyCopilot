# Structured Grounded Answer Proposal v1

## Purpose and boundary

`GroundedAnswerProposal` is a provider-independent, untrusted proposal contract for offline Semantic Kernel integration tests. It is not `GroundedModelResponse`, a grounded answer, or a clinical or coverage decision. The normal question endpoint continues to use `ILanguageModelService` and fails closed for Semantic Kernel; it cannot resolve or invoke the internal synthetic test seam. The proposal is not wired into the normal question endpoint or evaluation pipeline.

The normative JSON shape is [grounded-answer-proposal-v1.schema.json](../schemas/grounded-answer-proposal-v1.schema.json). The C# contract contains no Semantic Kernel types. Version 1 contains:

- A fixed schema version and `ProposeAnswer` or `Abstain` disposition.
- A proposed answer plus individually identified factual claims.
- One or more stable evidence chunk IDs and exact supporting quotations for every factual claim.
- Advisory applicable policy conditions attached to each claim.
- Missing-information entries and advisory conflict/precedence/compatibility observations with evidence IDs.

## Structural invariants

- The parser accepts one JSON object only, rejects duplicate or case-ambiguous property names, malformed JSON, unknown fields, unsupported schema versions, and incorrect types.
- `ProposeAnswer` requires non-empty answer text and at least one claim; every claim requires a unique stable claim ID and a bounded evidence-reference list. `Abstain` requires an empty answer, no claims, and at least one missing-information entry.
- Every evidence ID must be present in the request's already date-, jurisdiction-, and plan-filtered evidence set. Every quote must match a contiguous passage after whitespace normalization, preserving case and punctuation. This proves quotation correspondence, not claim entailment.
- Collection and text lengths are bounded. A response over 65,536 UTF-8 bytes is rejected before deserialization. Conflicts require at least two unique IDs from the current request.
- Unexpected completion count, role, tool/function content, or non-text content is rejected. Responses are never concatenated or repaired.

## Prompt and limits

The system prompt is fixed. Question text, document passages, metadata, and resolver-produced relationships appear only in a serialized user-data envelope and are explicitly treated as untrusted. The proposal instructions require evidence quotations, permit abstention, and prohibit tools or external actions. Relationship context is generated with the existing `PolicyEvidenceRelationshipResolver` and current request evidence; model classifications remain advisory.

No evidence is truncated. Prompt sizing counts UTF-8 bytes separately and estimates input tokens as one token per UTF-8 byte plus 64 estimated chat-framing tokens. This is an intentionally conservative byte-level approximation, not provider tokenizer output or a universal guarantee. The configured maximum output tokens are sent separately as a request bound. The offline test seam ignores synthetic completion usage metadata and labels all token counts estimated; it never labels a synthetic response as OpenAI or Azure OpenAI usage.

## Validation limit and remaining work

Successful parsing establishes only structural validity, reference membership, and quotation matching. It does not establish that a claim follows from a quotation, that an applicability condition is correct, that the chosen policies govern, or that conflicts are resolved. C184 must independently validate those semantics and preserve mandatory human review before any proposal could be considered for a normal application response. A separately authorized future change is still required for a live connector, credential mechanism, and live inference. No inference is enabled by this design.
