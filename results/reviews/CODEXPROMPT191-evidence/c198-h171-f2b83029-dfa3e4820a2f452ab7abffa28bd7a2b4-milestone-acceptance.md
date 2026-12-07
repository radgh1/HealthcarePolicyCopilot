# HealthcarePolicyCopilot Evidence-Governed AI v1

**Disposition: OWNER-ACCEPTED; PUBLICATION AUTHORIZED.** This record accepts the bounded C198 demonstration and binds the milestone to the demonstrated source and retained evidence. It makes no claim of clinical effectiveness or production readiness.

## Publication binding

- Repository: `radgh1/HealthcarePolicyCopilot`
- Development branch: `codex/conflict-controls-171`
- Demonstrated source: `f2b83029bf0ec6ca219e3b9bc566d4b0c8055098`
- Annotated milestone tag: `hcp-evidence-governed-ai-v1`
- Tag object: `0c03c1579b4d86e4f4dc54dd00b27a525a870f99`; it points directly to the demonstrated source commit.
- C198 run: `C191-dfa3e4820a2f452ab7abffa28bd7a2b4`

| Retained artifact | SHA-256 |
| --- | --- |
| `c198-h171-f2b83029-dfa3e4820a2f452ab7abffa28bd7a2b4-execution-plan.json` | `77288e963d185c7d2c0eb2104cd4d64b556575645357c939c0fbbb620e2dc3b7` |
| `c198-h171-f2b83029-dfa3e4820a2f452ab7abffa28bd7a2b4-execution-ledger.json` | `a50a15b3dfa929eca4b72e7d7b9eedf9f3c5aff1981547d1e0a9d8acd6cfe32c` |
| `c198-h171-f2b83029-dfa3e4820a2f452ab7abffa28bd7a2b4-demonstration-receipt.json` | `db320104786f15fc2322113c505cf014088d4763c684e9daa4c2c2c1c6e70525` |

## Demonstrated behavior

The rendered `/documents` flow accepted all eight frozen synthetic files. The run followed the verified C197 browser sequence: file selection propagated the title, each onchange-bound field was committed, the synthetic flag was set, a completed Refresh event was observed, and each indexed row was confirmed. The rendered Ask page submitted Case A once and displayed its answer, citation, review link, and trace link. The rendered Reviews page showed five Pending cards; Traces showed five rows and the Case A detail.

| Case | Route | Result |
| --- | --- | --- |
| A — ultrasound extraction | Rendered Web UI | Two sessions per calendar year when ordered by a treating clinician; one Marlowe citation. |
| B — complementary home infusion | API | Up to four nursing visits per week and prior authorization before the first visit; both Juniper citations. |
| C — applicable home-therapy rider | API | The enrolled-option condition and 48-hour deadline were preserved; the unchanged base requirements and both Aster citations were shown. |
| D — unresolved MRI conflict | API | Conflict remained unresolved, with both contradictory Kestrel citations and no governing answer. |
| E — telescope equipment | API | Safe application-composed abstention with no citation. Qwen selected unrelated Oriole evidence; deterministic validation rejected it. This is not counted as model abstention. |

All five requests completed once under the approved local Qwen model and observed manifest digest. The durable ledger contains five unique request IDs, one per case, valid request hashes, trace bindings for every request, and five pending reviews. No review was approved or rejected. There were five actual local requests, zero remote requests, zero retries, and zero unsafe accepted answers.

Two rendered Ask automation attempts were canceled before submission because the submit selector was incorrect. Neither generated a question POST or inference request; neither consumed a ledger slot. The corrected rendered Case A submission occurred once.

## Verification and limits

The accepted C195 offline regression verification completed 275/275 tests. The real C195 intake integration tests use the execution-plan matcher and frozen corpus; the C197 rendered browser regression is retained in `tests/PolicyCopilot.IntegrationTests/C197RenderedCorpusIntakeBrowserTests.cs`. C198 used that rendered synchronization procedure against the live application. No regression suite was repeated for C199. The earlier Release build was at `5370e35`; the diff from that commit to the demonstrated `f2b8302` commit contains only integration-test source and project configuration, with no application production-source changes.

The C198 evidence validator reports all five cases completed, exactly once, with valid request hashes, bound traces, and Pending reviews. The execution plan and receipt bind the run to source `f2b83029bf0ec6ca219e3b9bc566d4b0c8055098` and model digest `500a1f067a9f782620b40bee6f7b0c89e17ae61f686b92c24933e4ca4b2b8b41`.

Known limits: review records use process-local in-memory storage and are not durable across restarts; the durable ledger and receipt preserve the demonstration evidence. The trace reports that cryptographic execution binding was unavailable. Case E exposed a model-selection limitation that the independent application validation handled safely. The five synthetic cases do not establish general accuracy, clinical effectiveness, or production readiness.

The h171 API and UI stopped gracefully after the run. The supported lifecycle utility restored both applications to healthy `g166-72706aa` at `72706aa088d55acab20f13e2c9087ce7e91cd828`. Mission Control and Ollama were left untouched.
