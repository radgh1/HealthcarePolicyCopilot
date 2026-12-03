# CODEXPROMPT182 — HCP Semantic Kernel Integration Foundation

## Objective

Begin the real LLM integration phase of HealthcarePolicyCopilot by introducing a configurable Semantic Kernel language-model implementation behind the existing application abstraction.

Preserve the published deterministic reasoning engine as the default provider and regression reference.

Continue supervised Codex engineering.

OrbWeaver autonomous runtime development remains suspended.

## 1. Published baseline

Repository:

`radgh1/HealthcarePolicyCopilot`

Published main:

`6443f2a8cf6b41b3a6952dcfc7bb5a0ffd975e07`

Published milestone:

`hcp-multidocument-reasoning-v1`

Annotated tag object:

`75dda26e6661fea3e99c68591bc0db165ecd7e35`

Existing topic branch:

`codex/conflict-controls-171`

Synchronized topic starting commit:

`abae8602b33e737058beee0ffee421117351a269`

Reuse the existing HCP engineering workspace at OrbWeaver/.worktrees/h171.

Preserve all five published HCP milestone tags.

Baseline verification:

- Release build: zero warnings and errors.
- Solution tests: 134/134.
- V1: 6/6 scored cases.
- V2: 10/10.
- Citation precision and coverage: 10/10.
- Historical 96-, 104-, and 119-test inventories preserved.

Current 134-test inventory SHA-256:

`3fbe4f59baa0907545335aa9959ead4ae9db3d4ad4a5a794a6d1d999837fa817`

## 2. Inspect existing architecture

Review:

- ILanguageModelService.
- GroundedModelResponse.
- PolicyQuestionService.
- PolicyEvidenceRelationshipResolver.
- DeterministicGroundedLanguageModelService.
- Infrastructure dependency injection.
- LocalRagOptions.
- API configuration.
- Usage cost calculation.
- Audit and telemetry redaction.
- API system status and dashboard provider reporting.
- Evaluation service registration and provider overrides.
- Architecture tests.
- Repository AGENTS.md and existing design documentation.

Identify the smallest integration surface.

Do not introduce a competing orchestration framework or duplicate existing application abstractions.

## 3. Semantic Kernel dependency assessment

Inspect the current official Semantic Kernel .NET documentation and package metadata.

Select a compatible stable package version supporting the existing net8.0 infrastructure project.

Prefer only the necessary chat-completion packages.

Record:

- Exact package names and versions.
- Target-framework compatibility.
- Direct and transitive dependencies.
- Licensing.
- Known dependency vulnerabilities, where information is available.
- Estimated local storage impact.
- Provider configuration requirements.

Normal package metadata retrieval and required NuGet restore are authorized.

No model downloads, additional runtimes, cloud-resource provisioning or inference expenditure are authorized.

Do not introduce preview packages without documenting the requirement and stopping for approval.

Keep Semantic Kernel dependencies within the infrastructure layer.

## 4. Configurable language-model provider

Implement the minimal provider configuration and dependency injection required to support:

- Deterministic.
- SemanticKernel.

Deterministic must remain the default.

The Semantic Kernel implementation must use the existing ILanguageModelService boundary or a minimal compatible extension justified by actual requirements.

Do not expose Semantic Kernel types through application or domain contracts.

Support configuration for the provider's eventual:

- Connector type.
- Endpoint.
- Model or deployment identifier.
- Request timeout.
- Maximum output tokens.
- Context size limit.
- Credential source.

Use validated, strongly typed configuration.

Do not store credentials in source, appsettings files, test fixtures, prompts, review records or logs.

Do not automatically discover or use existing provider credentials.

Enabling a provider must not automatically trigger a model request.

Unsupported or incomplete provider configuration must fail explicitly and safely.

Do not silently fall back to the deterministic provider.

## 5. Offline Semantic Kernel integration

Implement a minimal Semantic Kernel adapter and exercise its actual chat-completion integration through a deterministic test double.

Demonstrate:

- Dependency injection resolution.
- Provider selection.
- Construction of a bounded chat request.
- Cancellation propagation.
- Timeout enforcement.
- Model and provider identity reporting.
- Safe handling of missing or invalid configuration.
- Explicit distinction between estimated and provider-reported token usage.

Do not implement full probabilistic policy reasoning during this assignment.

Do not expose unvalidated generated answers through the normal application question endpoint.

If the Semantic Kernel path cannot safely produce a validated response yet, fail closed or return an explicitly identified experimental unavailability result.

Keep live inference disabled.

Use deterministic test responses only, clearly identified as synthetic.

## 6. Evaluation isolation

The existing evaluation endpoints and their test-provider overrides must remain deterministic unless explicitly invoked through a future authorized experimental evaluation path.

Ensure that changing application provider configuration cannot silently cause V1 or V2 evaluations to use a live provider.

Preserve the existing evaluation fixtures, scoring rules, thresholds and independent acceptance criteria.

Inspect the current provider identity reporting in:

- API system status.
- Dashboard.
- Trace endpoints.
- Usage telemetry.
- Evaluation responses.

Remove or isolate misleading hardcoded provider reporting where necessary.

Report actual configured provider and actual execution provider separately where appropriate.

Never label a deterministic substitute as a live LLM response.

## 7. Safety boundaries

Preserve the existing:

- Date, plan and jurisdiction applicability filtering.
- Evidence selection and relationships.
- Citation validation.
- Abstention.
- Conflict escalation.
- Pending human review.
- Prohibition on automatic final care or authorization decisions.

Treat retrieved document content as untrusted data, not executable instructions.

Do not enable automatic function calling, plugins, autonomous agents or external tool execution.

Keep the provider isolated from external actions.

No patient data may be used.

Do not claim production readiness, HIPAA compliance or clinical validation.

## 8. Regression tests

Preserve all existing 134 test identities.

Add focused tests covering:

- Default deterministic configuration.
- Explicit Semantic Kernel selection.
- Unknown provider rejection.
- Invalid configuration rejection.
- Disabled live inference.
- Offline chat-completion request construction.
- Cancellation and timeout.
- Safe provider failure.
- Correct provider attribution.
- No silent fallback.
- Deterministic evaluation isolation.
- Preservation of application safety boundaries.

Prove that no external network inference call occurs during tests.

Do not simulate passing product evaluations and present them as actual LLM evaluations.

Record a separately expanded test inventory and its SHA-256 digest.

## 9. Verification

Run the actual Release build and complete solution test suite.

Require:

- Zero warnings and errors.
- Zero failed or skipped tests.
- All original 134 identities preserved.

Execute the unchanged actual V1 and V2 evaluation pipelines using the deterministic provider.

Preserve:

- V1: 6/6.
- V2: 10/10.
- Citation precision and coverage: 10/10.
- Explicit precedence: 3/3.
- Conflict recognition: 2/2.
- Unresolved escalation: 2/2.
- Mandatory human review: 3/3.
- No-answer accuracy: 4/4.
- Recall@5: 11/11.
- Q10 correction: 1/1.

Retain authenticated TRX results, actual evaluation responses and source hashes.

Report offline Semantic Kernel verification separately from deterministic product evaluation.

## 10. Workspace and resource discipline

Accepted aggregate consolidation baseline:

`1,509,029,607 bytes`.

Current aggregate:

`1,587,751,929 bytes`.

Reuse existing workspaces.

No additional sibling directories, redundant clones or development worktrees.

Use the existing NuGet package cache.

Measure new direct and transitive dependency storage, including material growth outside the primary workspace.

Do not create redundant package caches.

Clean up generated build and evaluation outputs after preserving essential evidence.

Do not retry previously denied deletions.

Do not remove active build-server diagnostics.

Maintain the 3 GB primary ceiling and 500 MB reserve.

Measure primary and aggregate workspace storage before and after execution.

## 11. Review and synchronization

Save:

- `docs/prompts/CODEXPROMPT182.md`
- `results/reviews/CODEXPROMPT182-review.txt`

Also produce a concise architecture decision record documenting:

- Provider abstraction.
- Semantic Kernel package decision.
- Dependency direction.
- Provider configuration.
- Evaluation isolation.
- Credential handling.
- Live-inference authorization boundary.
- Remaining work required for actual grounded LLM responses.

Record implementation changes, actual verification results, retained artifacts, dependency footprint and limitations.

Synchronize the existing HCP topic branch after workflow-impact auditing.

## Constraints

No live inference calls, paid APIs, real patient data, cloud provisioning, model downloads, autonomous dispatch, OrbWeaver runtime changes, GitHub Actions, new PRs, deployments, application restarts or main publication.

No changes to published milestone tags.

No automatic final authorization or clinical decisions.

## Final disposition

`HCP_SEMANTIC_KERNEL_FOUNDATION_READY_FOR_OWNER_REVIEW`

or

`BLOCKED` with a precise explanation.

Stop for owner review before structured LLM answer generation or any live inference authorization.
