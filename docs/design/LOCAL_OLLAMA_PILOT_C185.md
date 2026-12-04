# Local Ollama pilot connector — C185

## Boundary

This is an isolated synthetic-data pilot. `OllamaLocalChatCompletionService` implements Semantic Kernel's existing `IChatCompletionService` contract inside Infrastructure. `PolicyCopilot.LocalOllamaPilot` constructs it directly; the ordinary application host does not register it. The normal question path remains fail-closed when Semantic Kernel is selected, and deterministic evaluations continue to use the deterministic provider.

The pilot command uses HCP's existing synthetic document ingestion, in-memory retrieval, date/jurisdiction/plan applicability, relationship resolver, structured prompt builder, C183 parser, and C184 independent validator. A proposal reaches the application answer composer only when C184 accepts it. Every disposition remains pending human review; the model cannot issue a care, coverage, or authorization decision.

## Connector contract

The connector sends one non-streaming `POST /api/chat` to a configured literal loopback IP. It disables redirects, proxy use, cookies, and credentials; rejects cloud model aliases; sends the existing HCP proposal JSON schema; supplies `num_ctx`, `num_predict`, and temperature zero; and does not send tools. Request/response body sizes, message count, context, output tokens, timeout, call count, aggregate call time, and one-call-per-case are bounded. No call is retried. The durable request ledger records the exact serialized request before transport and the provider response or failure afterward; an incomplete ledger prevents replay.

Provider-reported `prompt_eval_count`, `eval_count`, and timing fields remain nullable. No estimated count is labeled as provider-reported. The pilot request identifier is generated locally for evidence correlation and is not represented as an Ollama-issued request ID.

The production prompt still contains each complete evidence passage and its applicability metadata. Relationship edges retain source/target evidence IDs, relationship type, and applicability constraints. Duplicated relationship quotations and metadata already present in the evidence entries are omitted so the complete rider case fits the installed model's conservative context bound. Regression coverage verifies both full passages remain present and the precedence edge is retained.

## Model identity and execution boundary

Preflight reads the local Ollama version, model inventory, manifest digest, size, format, family, quantization, context, and capability using read-only metadata endpoints. The current plan names the already installed `llama2:latest` model and records its observed manifest digest. Inference sends the explicit model name; Ollama's chat API does not bind the request to the manifest digest. The before/after digest comparison detects inventory changes but is not a cryptographic guarantee of the weights loaded for an individual generation.

The API schema field is used only after the runtime's structured-output support is established from its installed version. The pilot does not call a model-pull API, discover credentials, use a proxy, use a cloud provider, or enable tools. A failed, malformed, truncated, or ambiguous response consumes its durable authorization slot and is never retried.

## Limits and next work

The authorization is assignment-scoped: at most five loopback generations, one per pre-registered case, no more than 300 seconds each or 1,200 seconds total, and at most 2,048 output tokens (the plan uses 512). No model download, paid inference, remote endpoint, or patient information is in scope.

The validator accepts complete extractive passages and exact evidence references; it is not a general entailment or paraphrase validator. This small, deterministic-context pilot cannot establish general model accuracy, production suitability, clinical validation, or HIPAA compliance. Comparative evaluation, additional model requests, downloads, and normal application integration require separate owner authorization.
