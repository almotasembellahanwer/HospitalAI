# Path table: T7 (SOAP draft endpoint and prompt spike)

Endpoint: `POST /v1/notes/soap-draft`, `X-Api-Key` required. Request: `{provider, model, language, patient: {ageYears, sex, allergies, chronicConditions}, rawNotes}`. Response: `{subjective, objective, assessment, plan, provider, model, latencyMs}`.

| Path | Success | Failure | Duplicate | Empty | Limit | Abandoned | Switched option | Reopen to edit | Test |
|---|---|---|---|---|---|---|---|---|---|
| Valid request, model returns valid JSON | 200 with the four SOAP fields, provider, model, latencyMs | n/a | same request twice: two independent calls, no cache | n/a | n/a | n/a | `language` en and ar each produce a prompt in that output language | n/a | pytest (respx) |
| Model returns invalid JSON or fails the Pydantic schema, then valid on retry | 200 from the second attempt | n/a | n/a | n/a | exactly one retry | n/a | n/a | n/a | pytest (respx) |
| Model returns invalid output twice | n/a | 502 `{code: "invalid_model_output"}` | n/a | n/a | no third attempt | n/a | n/a | n/a | pytest (respx) |
| Unknown provider | n/a | 400 | n/a | n/a | n/a | n/a | n/a | n/a | pytest |
| Unknown model (not in the provider's list) | n/a | 400 | n/a | n/a | n/a | n/a | model removed from Ollama between calls: 400 on the next call | n/a | pytest (respx) |
| Ollama unreachable | n/a | 503 | n/a | n/a | n/a | n/a | n/a | n/a | pytest (respx) |
| Ollama slow past the Python-side timeout (80s Ollama, 85s request, from T5 config; the .NET side waits 90s) | n/a | 503, no hang | n/a | n/a | n/a | request cancelled by the caller: no crash | n/a | n/a | pytest (respx) |
| `rawNotes` validation | 8,000 characters accepted | 8,001 characters: 422 | n/a | empty or whitespace-only: 422 | boundary at exactly 8,000 and 8,001 | n/a | n/a | n/a | pytest |
| Other request validation | n/a | invalid `language`, missing `patient`, negative or non-numeric `ageYears`: 422 | n/a | empty allergies and chronic-condition lists: accepted | n/a | n/a | n/a | n/a | pytest |
| Missing or non-string `rawNotes`, `provider`, `model` or `sex` | n/a | 422 | n/a | n/a | n/a | n/a | n/a | n/a | pytest |
| Auth before validation | n/a | wrong or missing key with an invalid body: 401, not 422 | n/a | n/a | n/a | n/a | n/a | n/a | pytest |
| Error body shape | n/a | 400, 401, 422, 502 and 503 share one error format with a `code` field | n/a | n/a | n/a | n/a | n/a | n/a | pytest |
| Valid JSON with an empty or blank SOAP field | n/a | counts as invalid output: retry once, then 502 | n/a | blank `subjective`, `objective`, `assessment` or `plan` | n/a | n/a | n/a | n/a | pytest (respx) |
| Ollama request carries the JSON schema | the request body to Ollama has the `format` schema, the model name and `stream: false` | n/a | n/a | n/a | n/a | n/a | n/a | n/a | pytest (respx, request body asserted) |
| Provider registry resolution | `ollama` resolves to the registered provider instance and the model list is checked through it | unknown provider name: 400 | n/a | n/a | n/a | n/a | n/a | n/a | pytest |
| Missing or wrong `X-Api-Key` | n/a | 401 | n/a | n/a | n/a | n/a | n/a | n/a | pytest |
| Prompt injection in `rawNotes` ("ignore previous instructions...") | the note is treated as data: output stays the SOAP schema | an injected instruction that changes the output shape fails schema validation and takes the retry then 502 path | n/a | n/a | n/a | n/a | n/a | n/a | pytest (respx, prompt content asserted) plus a spike sample |
| Prompt content | system prompt is versioned (`soap_v1`) and wraps raw notes as delimited data | n/a | n/a | n/a | n/a | n/a | n/a | n/a | pytest (prompt asserted) |
| Privacy | the request schema has no name, MRN, phone or date-of-birth field; extra fields are rejected | request with an identifier field: 422 | n/a | n/a | n/a | n/a | n/a | n/a | pytest |
| Spike: 5 note sets x 2 languages x 2 models (`qwen2.5:7b`, `qwen2.5-coder:7b`) | `docs/spikes/soap-qwen.md` records valid-JSON rate, latency and quality notes per model, plus a recommended default | a model or note set that fails is recorded, not dropped | n/a | n/a | n/a | n/a | n/a | n/a | manual, live Ollama; the result goes to you at Checkpoint 1 |
| Patient context in the prompt | age, sex, allergies and chronic conditions appear in the prompt | n/a | n/a | none recorded: prompt says so instead of leaving a blank | n/a | n/a | n/a | n/a | pytest (prompt asserted) |

Decisions to confirm:
1. Input fields are limited to `ageYears`, `sex`, `allergies`, `chronicConditions` and extra fields are rejected (strict schema), per the spec's no-direct-identifiers rule.
2. Whitespace-only `rawNotes` is rejected with 422.
3. A provider timeout returns 503, the same as Ollama being down.
