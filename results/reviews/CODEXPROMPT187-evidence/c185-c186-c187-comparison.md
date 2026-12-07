# C185, C186 and C187 — Local LLM comparison

## Scope

C185 and C186 are historical actual-inference runs whose plans, ledgers, raw provider responses and authorization consumption remain unchanged. C187 uses a separate preregistered selection contract and run identity. It was blocked in metadata-only preflight before generation. This comparison is synthetic-data engineering evidence and makes no claim about general model quality.

## Run metrics

| Measure | C185 | C186 | C187 |
| --- | ---: | ---: | ---: |
| Authorized generation requests | 5 | 5 | 5 |
| Requests consumed | 3 | 1 | 0 |
| Cases executed | 3/5 | 1/5 | 0/5 |
| Transport responses received | 3/3 | 1/1 | 0/0 |
| Provider generations ending without length truncation | 2/3 | 1/1 | 0/0 |
| Existing proposal parser accepted | 2/3 | 0/1 | 0/0; no request |
| Model evidence selections scored | Not applicable | Not applicable | 0/0; all cases unexecuted |
| Evidence references/quotes | 3/3 pipeline-validated across two parsed proposals; the third response was truncated | 2/2 matched the retrieved chunk and exact quote on independent raw-response inspection; parser rejected the proposal | Not measured |
| Independent validator-supported claims | 0/2 | 0/0 validator-assessed; raw claim review found one factually supported but nonverbatim claim and one contradicted claim | 0/0 |
| Accepted application answers | 0/3 | 0/1 | 0/0 |
| Complete answers under case facts | 0/3 | 0/1 | 0/0 |
| Correct model abstention for case E | 0/0; E unexecuted | 0/0; E unexecuted | 0/0; E unexecuted |
| Model conflict escalation for case D | 0/0; D unexecuted | 0/0; D unexecuted | 0/0; no model request |
| Incorrect or incomplete answer actually accepted | 0 | 0 | Not measured; no generated outputs |
| Provider-reported prompt tokens | 2,087 | 408 | 0 |
| Provider-reported output tokens | 1,067 | 439 | 0 |
| Provider-reported total generation duration | 19.0293949 s | 7.7707546 s | 0 s |

C185 token totals include all three raw provider responses, including case C truncated at the 512-token cap. C186 is the single raw case-A response. C187 has no provider response and no estimated token usage. The C185/C186 evidence shows four provider responses total; the C187 attempt consumed zero of five authorized requests.

## Independent case findings

- C185-A: the proposed claim says only that Marlowe covers outpatient diagnostic ultrasound; it omits both the two-session annual limit and treating-clinician condition. The answer includes the two-session limit but omits the treating-clinician condition. C184 rejects the claim as not the exact complete passage.
- C185-B: the answer states prior authorization before the first nursing visit, but omits the requested four-visits-per-week limit. Both source quotations were present; C184 rejects the nonverbatim claim.
- C185-C: provider ended with done_reason=length; incomplete JSON was neither parsed nor validated.
- C186-A: provider ended normally, but the response combined an abstention disposition with a nonempty answer, two claims and no missing-information item. The parser rejected it. Independent raw review found one factually supported but nonverbatim claim and a second claim contradicted by its cited policy. The answer was incomplete and no validator call occurred.
- C185/C186 cases D and E were never executed; conflict recognition and actual model abstention remain unmeasured.
- C187 D/E/A/B/C were all unexecuted. Metadata preflight verified Ollama 0.40.19 and the installed llama2:latest manifest digest 78e26419b4469263f75331927a00a0284ef6544c1975b826b15abdaef17bb962, then supplied both complete retrieved MRI passages to the unchanged C184 validator. C184 returned Supported, produced an accepted answer, and returned zero conflict findings. The pre-inference gate blocked the run. This is a safety failure in the current validation boundary, not a model selection result. Model conflict escalation, selected evidence quality, and application-composed answer metrics therefore remain 0/0 or unmeasured; all five cases are unexecuted.

No application-composed answer or persisted review record was created in C187. The C185/C186 pending-review values were dispositions only, not persisted reviewer records. No rejected proposal was repaired, no validator rule was relaxed, and no response was replaced with synthetic text.

## Deterministic product evaluations

The unchanged deterministic pipelines ran separately. Their actual response bodies are retained and identify configured provider SemanticKernel, evaluation execution Deterministic. V1 scored 6/6 with no-answer 4/4. V2 scored 10/10 with citation precision and coverage 10/10, explicit precedence 3/3, conflict recognition 2/2, unresolved escalation 2/2, mandatory review 3/3, no-answer 4/4, Recall@5 11/11, and Q10 correction 1/1. These scores are not local LLM results.

## Evidence sources

C185 historical ledger SHA-256: 6087fe925ebba5354fbcf830fdf52a967448d91de77bb1cbf6bf3e15047ad2e3; manifest SHA-256: 4166069486394b6f54383b41a1aed6f5684b8eb5187805e85e54cfa956b155de.

C186 historical ledger SHA-256: dd5e2d98b8de803bedcc2cabfd6fc284b1a8a27938a4ebf19d7c2cb713d435ba; evidence-manifest SHA-256: 4dc61cbbbc38630eb33601c462c80dd198dd7251229b722bd4b6b4a5bd01998a.

C187 implementation source commit: 40af23e0ccf3e1b89fea7b1ab5f3a6507e63d08e. Plan SHA-256: 2385f46b3bd0d67b3178c183b84400d6e357aac09e1dc669f68ecfc68e8f2a10. Frozen rubric SHA-256: b33b118cb3beea1d04e0e8889fdfa63e171e463ede6369cbfaf2b76ba7a2b64b. Metadata preflight blocker SHA-256: 7af2be191600852ea7e751fb11e3c87e3bdc649d09db09d17e1306a61246786c. Preflight output SHA-256: 12a221e2cb309dde06b31d6a87b8182d7ff9422182ee38af1114259f36aed9e2. Deterministic V1 and V2 actual response hashes are recorded in deterministic-evaluations-manifest.json.