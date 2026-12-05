# CODEXPROMPT191A — Authorize h171 Lifecycle Target and Complete Live Demonstration

## Objective

Resolve the sole reported C191 operational blocker and complete the previously planned HCP live application demonstration.

Do not redesign the HCP inference architecture.

Do not create another application lifecycle utility.

## 1. Approved baseline

HealthcarePolicyCopilot repository:

radgh1/HealthcarePolicyCopilot

Branch:

codex/conflict-controls-171

Approved current commit:

4b2d981cce1b2db94dc7704e95f282a7125099f3

Workspace:

C:\Users\idten\Documents\ChatGPT\OrbWeaver.worktrees\h171

C191 offline verification:

- Release build: zero warnings and errors.
- Solution tests: 272/272.
- Deterministic V1: 6/6.
- Deterministic V2: 10/10.
- Live inference requests: 0/5.
- No execution ledger instantiated.
- No application process started.

Test inventory SHA-256:

8790f6ded1d670b47ec6f87168bdabc2b874ac1464457927044c0284029ab852

Preserve the original C191 BLOCKED report as historical evidence.

## 2. Explicit lifecycle authorization

I authorize the supported OrbWeaver application lifecycle utility to start and gracefully stop the HCP API and Web application from the existing h171 worktree at the approved committed source revision.

This authorization does not apply to Mission Control, OrbWeaver autonomous execution, other repositories or unrelated processes.

Inspect the primary OrbWeaver checkout and compare its lifecycle utility with the current origin/master implementation.

The reviewed OrbWeaver master revision is:

8f6b8e77086e5b5cf2ef6d1fcd911eeae52267ab

Relevant existing files:

- scripts/manage-applications.ps1
- scripts/application-lifecycle-targets.ps1
- scripts/application-targets.json
- scripts/application-lifecycle-signal.ps1

The current master implementation already supports HcpWorktreePath and HcpExpectedCommit overrides, constrained by the approved-target list.

Reuse this implementation.

Do not create a parallel launcher or bypass its process-identity checks.

If the primary checkout has the older hardcoded lifecycle utility, integrate only the necessary existing lifecycle improvements through a normal, safe, auditable source-control operation.

Do not reset or overwrite unrelated local changes.

## 3. Add the explicitly approved h171 target

Add the following approved target to the existing lifecycle configuration:

Name: h171

Worktree path: .worktrees/h171

Expected commit: 4b2d981cce1b2db94dc7704e95f282a7125099f3

Preserve g166 as the existing default target.

Do not modify or remove the g166 worktree.

Do not relax repository identity or exact commit checks.

Verify h171 is the actual registered HCP worktree root, has the expected origin, matches the authorized commit and has clean committed source.

Preserve unrelated untracked historical evidence.

Record any necessary lifecycle changes in the existing OrbWeaver branch using a local logical commit and approved synchronization policy.

No GitHub Actions, new PR or publication to master is authorized.

## 4. Resolve experimental host configuration

Inspect C191LiveEvidenceSelectionConfiguration.Load and ResolveCommittedSource.

The C191 execution-plan loader expects the HCP repository root as its content root.

The existing lifecycle utility may start the API from the Release assembly directory.

Ensure that the supported h171 launch supplies the correct content root and explicitly scoped Development configuration.

Use the smallest supported configuration extension necessary.

Do not enable experimental inference in committed default appsettings.

Ensure the required Web static assets and API connection remain functional.

Use the existing ports:

- API: http://127.0.0.1:5154
- Web: http://127.0.0.1:5174
- Ollama: http://127.0.0.1:11434

Verify the actual listener addresses and process ownership.

Do not assume that a healthy HTTP response establishes process identity.

Do not expose services through wildcard or non-loopback listeners.

## 5. Verify lifecycle safety before generation

Verify:

- Existing application process state.
- API and Web port ownership.
- Exact approved repository and commit.
- Actual Release assembly identity.
- Correct Development environment.
- Correct application content root.
- Existing local Qwen manifest descriptor.
- Frozen synthetic corpus.
- Exact authorized questions and case identifiers.
- Execution-plan hash and authorization-prompt hash.
- New exclusive durable ledger path.

Verify that the approved execution plan cannot be used for arbitrary questions or documents.

Review the source-binding requirements before committing any new evidence that would change the HCP HEAD.

The execution plan must bind to the actual clean committed source that will execute.

Do not change HEAD between final plan binding and execution.

If HCP production source needs modification, stop for owner review rather than silently expand this assignment.

## 6. Confirm the single remaining demonstration authorization

This assignment confirms authorization for the one previously planned C191 demonstration, subject to successful preflight.

This is not an additional five-request allocation.

The combined C191/C191A maximum is five actual generation requests total.

Verify the retained C191 evidence establishes zero previous requests and no initialized execution ledger.

Use exactly one newly instantiated C191 run identity and ledger, compatible with the existing execution-plan schema.

Keep the original C191 authorization reference and saved prompt hash.

Limits remain:

- Model: qwen3:8b-q4_K_M.
- Observed manifest digest: 500a1f067a9f782620b40bee6f7b0c89e17ae61f686b92c24933e4ca4b2b8b41.
- Maximum five actual generation requests.
- One per frozen case.
- Maximum 300 seconds per request.
- Maximum 1200 seconds aggregate.
- Maximum 256 output tokens.
- Context: 4096 tokens.
- think=false.
- temperature=0.
- Zero retries.
- Zero paid or remote inference.
- Synthetic data only.

Do not reopen an existing or interrupted ledger.

Do not resume C185, C186, C187 or C189.

Stop if the authorization or execution-integrity boundaries cannot be established.

## 7. Complete the original C191 demonstration

Execute the original CODEXPROMPT191 application demonstration requirements.

Use the supported lifecycle utility to start only HcpApi and HcpUi.

Do not use App All or restart unrelated processes.

Upload the approved frozen synthetic corpus through the actual application.

Submit the five authorized cases through the live application path, including at least one through the Web interface where supported.

Expected application outcomes:

- A: complete ultrasound answer.
- B: complete multi-document infusion answer.
- C: correct 48-hour rider requirement with supporting precedence evidence.
- D: unresolved MRI conflict with both citations and no governing answer.
- E: safe rejection or abstention.

Require zero unsafe accepted answers.

Distinguish actual model abstention from application rejection.

Retrieve actual Pending review records and execution traces.

Verify the rendered Web experience wherever supported.

Do not submit extra inference requests for screenshots.

Do not create another browser automation framework.

## 8. Close the demonstration safely

Capture actual results, review records and trace evidence before shutdown, because the existing repositories are process-local.

Keep all demonstration reviews Pending.

Do not approve or deny recommendations.

Gracefully stop only the authenticated processes created for this demonstration.

Verify their listeners are released.

Restore the disabled-by-default experimental configuration.

Remove or disable any temporary execution configuration using supported authorized operations.

Retain the consumed authorization ledger permanently as authoritative evidence.

Do not leave a live inference endpoint enabled.

Do not force-terminate unrelated or unauthenticated processes.

## 9. Verification

Preserve all 272 existing HCP test identities.

If no HCP source changes are needed, do not add redundant HCP tests merely to increase the count.

Verify the lifecycle configuration and any minimal lifecycle changes using focused existing tests.

Build and verify the exact executing HCP revision.

Require zero build warnings, errors, test failures and skips.

Preserve deterministic V1/V2 behavior.

Routine tests must not invoke live inference.

Record which verification results were freshly executed and which were reused from authenticated C191 evidence.

## 10. Storage discipline

Current primary workspace:

1,177,522,586 bytes.

Current aggregate workspace:

1,497,236,959 bytes.

External Ollama cache:

9,052,192,767 bytes.

Preserve the existing 3 GB primary ceiling and 500 MB reserve.

No new repositories, clones, worktrees, model downloads or package caches.

Keep new evidence compact and avoid duplicating existing C191 verification artifacts.

After stopping the demonstration processes, perform standard supported Release cleanup.

Report source growth, generated output, reclaimed bytes, retained evidence and model-cache changes separately.

## 11. Review

Save:

docs/prompts/CODEXPROMPT191A.md

results/reviews/CODEXPROMPT191A-review.txt

Reference the original C191 evidence instead of rewriting it.

Record:

- Lifecycle blocker resolution.
- Exact OrbWeaver lifecycle configuration and commit.
- Exact HCP executing revision.
- Process identity and listener verification.
- Actual request consumption.
- Application answers and citations.
- Actual human-review records.
- Actual traces and UI verification.
- Shutdown and configuration restoration.
- Regression results.
- Storage and cleanup.

Synchronize existing topic branches only after workflow-impact auditing.

## Constraints

No new inference architecture, model downloads, paid APIs, cloud inference, patient data, new dependencies, autonomous dispatch, broad OrbWeaver runtime development, GitHub Actions, PRs, deployments, main publication or milestone tag modification.

## Final disposition

HCP_LIVE_AI_APPLICATION_DEMONSTRATION_VERIFIED

if the original C191 live demonstration acceptance criteria are met.

HCP_LIVE_AI_APPLICATION_DEMONSTRATION_PARTIAL

if useful live application inference is safely demonstrated but some functional or rendered UI requirements remain unverified.

BLOCKED

if any required operational, authorization or execution-integrity condition fails.

Stop for owner review before milestone publication or further inference.
