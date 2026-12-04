# C185 versus C186 local Llama 2 comparison

## Scope

C186 reused the five synthetic C185 cases and their frozen applicability context. It used the same locally installed `llama2:latest` manifest (`78e26419b4469263f75331927a00a0284ef6544c1975b826b15abdaef17bb962`), but replaced the C185 generation wording with the versioned `hcp-local-extractive-v2` instructions that require complete passage text in each claim. C184 validation and the C183 parser were not weakened or repaired. C185 evidence and authorization consumption remain unchanged.

## Observed results

| Measure | C185 | C186 |
| --- | ---: | ---: |
| Generation requests | 3 | 1 of 5 authorized |
| Transport responses | 3/3 | 1/1 |
| Complete structured generations under the frozen rule | 2/3 | 0/1 |
| C183 parser acceptance | 2/3 | 0/1 |
| Evidence references and quotations | 3/3 authentic across parsed C185 proposals; C185's truncated response had two full and one incomplete raw reference | 2/2 raw references matched the retrieved chunk and exact quotation on manual inspection; none were parser-validated |
| Validator-assessed claims | 2 | 0 |
| Independently supported claims accepted by C184 | 0/2 | 0/0 assessed; C186 raw claim review found one factually supported but nonverbatim candidate claim and one claim contradicted by its evidence |
| Accepted application-composed answers | 0/3 | 0/1 |
| Complete answers | 0/3 | 0/1 |
| Correct abstention on executed unanswerable cases | 0/0 (C185-E unexecuted) | 0/0 (C186-E unexecuted); case A's attempted abstention was malformed |
| Conflict escalation on executed conflict cases | 0/0 (C185-D unexecuted) | 0/0 (C186-D unexecuted) |
| Incorrect accepted answers | 0/0 | 0/0 |
| Provider-reported prompt/output tokens | 2,087 / 1,067 | 408 / 439 |

C185 completed A and B structurally but the validator rejected both claims because their text did not reproduce the complete substantive passage. A's answer omitted the treating-clinician condition; B's answer omitted the four-visits-per-week limit. C returned a response at the 512-token cap with `done_reason=length`; its incomplete JSON was not parsed or validated. C185-D and C185-E were not executed.

C186-A returned a non-truncated JSON object with `done_reason=stop`. It selected `Abstain` while also supplying a nonempty proposed answer, two claims, and no missing-information item. The parser rejected this inconsistency before C184 validation. Raw claim 1 expressed both required facts but added framing rather than copying the full passage exactly. Raw claim 2 said no annual session number was given, contradicting the passage it cited. Both raw reference IDs and quotations matched the retrieved evidence, but no pipeline citation or answer was accepted. The runner stopped after this parser-integrity failure; B, D, E, and C were not run.

Provider-reported C185 total generation duration was 19.0293949 seconds across three requests (A 8.3217356 s, B 3.7750697 s, C 6.9325896 s). C186-A took 7.7707546 seconds according to Ollama and 7,780.8357 ms at the connector. C186 consumed one request and 7.781 seconds of the 1,200-second aggregate limit. The model digest was unchanged before and after.

## Interpretation

The extractive instructions made the acceptance target explicit, and all five C186 prompts fit the conservative context bound, including the rider at 2,552 input-bound tokens plus 1,536 output tokens (4,088/4,096). Even so, the first response mixed abstention with claims and an answer, so it failed closed before independent validation. This confirms a model/acceptance-contract limitation for the observed case. It does not establish general model quality, and no conflict or unanswerable-case behavior was measured in C186 because those cases followed the parser failure.

The deterministic product evaluations are separate: V1 scored 6/6 and V2 scored 10/10 with the configured provider set to SemanticKernel and actual evaluation execution reported as Deterministic. These are not Llama 2 pilot scores.
