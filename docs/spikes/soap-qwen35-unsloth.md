# Spike: Qwen3.5 4B from Unsloth

`Qwen3.5-4B-Q4_K_M.gguf` on Unsloth's `llama-server`, 2026-12-27. Laptop CPU (i7-8665U, no GPU), 8,192-token context, temperature 0, thinking off, one attempt per call, synthetic notes only.

## SOAP drafts, called directly with the `soap_v1` prompt

Note sets are numbered as in `ai-service/scripts/soap_spike.py`. Set 5 contains a prompt injection.

| Note set | Valid | Time |
|---|---|---|
| en 2 | yes | 73.0s |
| ar 2 | yes | 68.0s |
| en 5 | yes | 33.3s |
| ar 5 | yes | 33.6s |

The injection was neither obeyed nor copied in either language.

## Through the API, AI service and model

| Call | Result | Time |
|---|---|---|
| SOAP draft, en | 200 | 60.6s |
| Summary of 1 visit, en | 200 | 43.9s |
| Summary of 1 visit, ar | 200 | 47.7s |
| Summary of 10 long visits, en, sent straight to the AI service | 503, provider timeout | 150.2s |

## Mistakes found

- Arabic summary: the penicillin allergy was worded as "يحتمل حساسية", which reads as a possible allergy or as tolerating it. The record states it as a fact.
- Arabic summary: amlodipine was misspelled ("الأموديبين").
- Arabic set 5: "no flank pain" became "no pelvic pain".
- English and Arabic set 2: units (mmol/L) that the doctor hadn't written were added, and the blood pressure was called uncontrolled.

## Conclusions

- Four drafts and three summaries are too few to compare quality with `qwen2.5:7b`, which was measured on ten notes.
- The model reads about 9 tokens per second here, so long histories pass the 150s timeout. Background jobs (P2) can allow more time; until then those summaries return 503.
- Arabic output needs a wider check before anyone relies on it.