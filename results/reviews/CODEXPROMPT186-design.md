# CODEXPROMPT186 Design Note

## Contract and boundary

C186 uses the existing `SemanticKernelGroundedLanguageModelService` local-pilot entry point, `IChatCompletionService` boundary, C183 structured proposal parser, and unchanged C184 independent validator. The normal application path stays fail-closed and the local connector is not registered in the API or deterministic evaluation host. The only execution command is the explicit, one-shot C186 pilot mode; the C185 command is sealed against replay.

The versioned `hcp-local-extractive-v2` instructions require each claim to copy a complete substantive passage, include its exact quotation and chunk reference, preserve material conditions and language, cover every question part, include both sides of unresolved conflicts, and abstain on insufficient evidence. Retrieved policy content remains untrusted. No validator change, answer repair, tool execution, external action, or final decision was added.

## Context and relationship representation

The existing conservative bound remains UTF-8 prompt bytes plus 64 protocol tokens. The model context remains 4096. C186 reserves 1024 output tokens for A, B, D, and E, and 1536 for rider case C, subject to committed preflight verification. Each case's context and output budgets are authenticated in the prompt hash and checked again before execution.

The compact request retains every complete evidence passage, chunk ID, title, effective and expiration dates, evaluation date, jurisdiction, plan, and member condition. Relationship direction and type remain explicit. Repeated jurisdiction, plan, active-date conditions are supplied once through case applicability context; passage-stated relationship conditions point to zero-based evidence indexes; nonredundant relationship constraints remain attached to their edges or shared across all edges. This avoids repeated long chunk IDs and repeated constraint text without removing source evidence.

## Run identity and evidence

The C186 plan hash binds the five-case order and budgets, model name and observed manifest digest, authorization limits, prompt version, and preregistered rubric digest. Preflight records the committed source head, model inventory and context metadata, complete retrieved evidence, prompt text and hashes, and zero inference calls. The durable C186 ledger uses its own schema and run ID; every request is reserved before POST and cannot be retried.

Ollama `/api/show`, `/api/tags`, and `/api/version` inspection is read-only metadata inspection. Generation, when executed, uses only `POST /api/chat` to literal loopback with non-streaming JSON-schema output, temperature zero, fixed model name, per-case context/output limits, no tools, no proxy, and redirects disabled. The observed manifest digest is checked before and after but is not a digest-bound execution guarantee.

## Temporary artifact lifecycle

| Artifact | Purpose | Disposal review point |
| --- | --- | --- |
| `results/chatgpt/CODEXPROMPT186-*` terminal logs | Preserve bounded targeted build/test diagnostics and iteration outcomes. | Closeout; retain concise logs if useful, remove only after the final evidence package is authenticated. |
| `results/reviews/CODEXPROMPT186-evidence/release-trx/` | Authenticate the full Release solution suite. | Closeout; retain TRX and inventory as verification evidence. |
| `results/reviews/CODEXPROMPT186-evidence/deterministic-evaluations/` | Retain actual V1/V2 API evaluation responses emitted by the in-process test host. | Closeout; retain response bodies and their hashes. |
| C186 plan, preregistered rubric, preflight, request ledger, summary, adjudication, and evidence manifest | Bind authorization, preserve all request/response data, and support independent comparison. | Closeout; retain as essential experiment evidence. |
| Existing Release `bin/obj` outputs | Build and test the existing checkout without creating another worktree. | Closeout; review generated size, and do not delete ambiguous or protected historical data. |

The expected changed source is limited to the infrastructure prompt/ledger/connector, the isolated pilot plan/runner, and focused pilot tests. No new sibling repository, clone, model cache, deployment, application restart, or persistent development worktree is created. C175/C184/C185 denied cleanup targets and superseded untracked evidence are excluded from staging and untouched.
