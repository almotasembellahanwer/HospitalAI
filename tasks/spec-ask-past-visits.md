# Spec: Ask about past visits

Status: approved 2027-01-02, including the "Ask first" changes to the database, package and contracts, the extra Clinical contract list for the background worker, no audit row for background indexing, the edge cases, and three decisions: AI requests may wait behind a question that first indexes visits, the embedding model name is set in the API and sent with each request, and the waits after a failed visit are kept in memory.

## Problem Statement

A doctor who opens a patient sees a short AI summary of the history. The summary covers at most 20 recent visits, uses only the assessment and plan, and answers no specific question. To find out when a medicine was changed, or whether a symptom was reported before, the doctor has to open the old visits one by one. With a long history and a patient waiting, that takes too long, and an older visit is easily missed.

## Solution

The patient page gets an "Ask about past visits" card. The doctor types a question in English or Arabic. The system finds the parts of this patient's signed visits that relate to it, asks the active AI model to answer from those parts only, and shows a short answer with numbered sources. Each source shows the visit date, the section and the original text, and links to the visit. When the visits don't hold the answer, the card says so instead of guessing.

## User Stories

1. As a doctor, I want to ask a question about a patient's past visits in my own words, so that I don't have to open every visit.
2. As a doctor, I want the search to cover all signed visits, not only the latest 20, so that old but important facts are found.
3. As a doctor, I want it to search all four SOAP sections, so that symptoms and measurements are found as well as diagnoses and plans.
4. As a doctor, I want every answer to cite the visits it came from, so that I can check it.
5. As a doctor, I want each source to show its visit date and section, so that I know how old the information is.
6. As a doctor, I want to read the original text of each source under the answer, so that I can check it without leaving the page.
7. As a doctor, I want to open a cited visit with one click, so that I can read it in full.
8. As a doctor, I want to be told when the visits don't contain the answer, so that I'm not misled by a guess.
9. As a doctor, I want a patient with no signed visits to show "No prior visits" at once, so that I don't wait for nothing.
10. As a doctor, I want answers only from the patient I have open, so that two patients' facts are never mixed.
11. As a doctor, I want unsigned drafts left out, so that unfinished notes aren't treated as facts.
12. As a doctor, I want a visit to be searchable on the first question after it is signed, so that answers are up to date.
13. As a doctor, I want to ask in Arabic about visits written in English, and the reverse, so that the language of the notes doesn't matter.
14. As a doctor, I want the answer in my chosen language, so that it matches the rest of the app.
15. As a doctor, I want source text shown exactly as it was written, so that nothing is lost in translation.
16. As a doctor, I want the newest visit always considered, so that questions about the current plan aren't answered from an old one.
17. As a doctor, I want to see my place in the queue and when the answer is being written, so that I know it is working.
18. As a doctor, I want to keep using the page while I wait, so that the question doesn't block my work.
19. As a doctor, I want a clear "AI unavailable" message and a retry button when it fails, so that I know what to do.
20. As a doctor, I want the answer labelled as AI output with the model's name, so that I treat it with care.
21. As a doctor, I want blank and overlong questions refused before sending, so that I can correct them at once.
22. As a doctor, I want a double click to ask only once, so that I don't wait behind my own duplicate.
23. As a doctor, I want the answer never saved into a visit note, so that only what I write and sign becomes part of the record.
24. As a doctor, I want my questions hidden from other doctors, so that my work stays private.
25. As a doctor using Arabic, I want the card, sources and dates to read correctly from right to left, so that it is easy to use.
26. As a doctor using a keyboard or screen reader, I want to reach the sources and hear when the answer arrives, so that I can use the feature too.
27. As a patient, I want my name, MRN, phone and date of birth kept out of AI requests, so that my identity is protected.
28. As an admin, I want answers to use the model I selected, so that one setting controls all written AI output.
29. As an admin, I want each question recorded in the AI audit log without its text, so that use can be reviewed without exposing clinical content.
30. As an admin, I want the rest of the app to work when the embedding model is missing, so that a setup mistake affects only this feature.
31. As an operator, I want existing signed visits to become searchable without a manual import, so that upgrading is simple.
32. As an operator, I want changing the embedding model to rebuild the search data by itself, so that old and new data are never mixed.
33. As a doctor, I want visits prepared for search before I ask, so that my first question about a patient isn't much slower than the next.
34. As a doctor, I want this preparation to give way to my own AI requests, so that it doesn't make me wait longer.
35. As a developer, I want a repeatable measurement of search quality, so that changes to splitting or models can be compared.

## Paths and edge cases

Every row describes what a caller, a doctor or an operator can observe.

### P1: `POST /api/patients/{id}/ai/questions`

| Id | Case | Expected result |
|---|---|---|
| P1.1 | Success: patient with signed visits, valid question | 202 with `{ jobId }` and a `Location` of `/api/ai/jobs/{jobId}`. The job is queued |
| P1.2 | Empty: patient has no visits, or only drafts | 202. The job is already `Completed` with `answer` null, `visitsSearched` 0, `model` null and no sources. No AI call, no audit row |
| P1.3 | Question missing, null, empty or only spaces | 400, nothing queued |
| P1.4 | Limit: 1 and 500 characters after trimming; 501 characters | 202; 400. Spaces around the question don't count and aren't stored |
| P1.5 | Unknown patient | 404. A blank question for an unknown patient is 400, because validation runs first |
| P1.6 | Permission: signed out; admin | 401; 403 |
| P1.7 | Permission: a doctor who never saw the patient | 202, as for reading visits |
| P1.8 | Retry: same key, same patient, same question, also 20 at once | The same `jobId`, one job, one audit row |
| P1.9 | Same key with another question, another patient or another AI operation | 409 `ai_jobs.key_reused` |
| P1.10 | Same key, question differs only by spaces around it | The same `jobId` |
| P1.11 | `Idempotency-Key` of 101 characters | 400 |
| P1.12 | Concurrent: the same question twice without a key | Two jobs, both answered. The screen prevents this (P7.7) |
| P1.13 | Limit: more than 10 AI requests in a minute; a sixth unfinished job | 429 `rate_limited`; 429 `ai_jobs.too_many`. Summaries and SOAP drafts count too |
| P1.14 | Failure: Redis down | 503 `ai_unavailable`, nothing queued |
| P1.15 | State conflict: a draft is signed just after the question is queued | The visit is included if it is signed when the job starts |
| P1.16 | Abandoned: the doctor leaves before the response | A job that was queued still runs and is audited |
| P1.17 | Switched option, reopen to edit | n/a: a question has no options and can't be changed once sent |

### P2: Question job

| Id | Case | Expected result |
|---|---|---|
| P2.1 | Success | `Completed` with the answer, `visitsSearched` as the number of signed visits, the answering model, and the cited sources in number order. One successful `Question` audit row |
| P2.2 | Source text | Identical to that part of the signed note, including line breaks and Arabic text. The date is the visit's creation date in UTC, as in the summary |
| P2.3 | The visits don't hold the answer | `Completed`, `answer` null, no sources, `visitsSearched` above 0, model filled. The audit row is a success |
| P2.4 | The answer cites `[2]` and `[5]`, one of them twice | Two sources, numbered 2 and 5. Numbers aren't changed and nothing repeats |
| P2.5 | Another patient's passage, or a draft, is the closest match | It is never sent to the AI service for this question and never returned |
| P2.6 | The answer is in a visit older than the latest 20 | It is found |
| P2.7 | The newest signed visit's first assessment or first plan passage isn't among the 8 closest | The missing ones are sent too. "Newest" means created last, as elsewhere in the app |
| P2.8 | Limit: fewer than 8 passages; newest visit already among the closest | All are sent, without duplicates. Never more than 10 passages |
| P2.9 | Some visits aren't indexed yet | They are indexed first, each saved on its own, then the question is answered from all of them. "Indexed" means indexed with the embedding model set in the API |
| P2.10 | All visits are indexed | Only the question is embedded |
| P2.11 | Limit: many unindexed visits with full-length sections | Texts are embedded in small batches, so no single call comes near the HTTP timeout. The job renews its lease and runs once. Other AI jobs wait behind it, which is accepted |
| P2.12 | Failure: embedding fails while indexing | The job fails with `ai_unavailable` and no answer is requested. Visits already saved stay, the failing one has no rows, and there is one audit row with the specific reason |
| P2.13 | Failure: embedding the question fails, or the answer call fails | The job fails with `ai_unavailable`; one audit row with the specific reason |
| P2.14 | Failure: one visit can't be embedded at all | Every question about that patient fails until it can. An incomplete answer is never given |
| P2.15 | Failure: a wrong number of vectors, a vector that isn't 1,024 numbers, a missing field, or another model name than the one sent | Audited as `invalid_response`. Nothing from that response is saved |
| P2.16 | The embedding server is down | Summaries and SOAP drafts keep working, also after the embedding circuit has opened |
| P2.17 | Concurrent: two questions, or a question and the worker, index the same visit | One set of passages is kept, no job fails, and each question writes its audit row |
| P2.18 | Retry after a failure | A new job that embeds only what is still missing |
| P2.19 | The API copy shuts down in the middle | The job returns to the queue and another copy finishes it. The stopped try is audited as `cancelled` |
| P2.20 | The API copy dies; it dies twice on one job | The job runs again after the lease ends; then it fails with `ai_unavailable` |
| P2.21 | The admin switches the model while the job waits | The model active when the job runs is used, audited and shown |
| P2.22 | The doctor switches the language while the job waits | The answer uses the language saved when the job runs |
| P2.23 | The embedding model was changed | Rows of the old model are ignored and the patient's visits are indexed again with the model now set in the API |
| P2.24 | Privacy | The API adds no name, MRN, phone, date of birth, patient id or visit id to any request. The question isn't in the audit row, logs or traces |
| P2.25 | Empty | n/a: a patient without signed visits never gets this far (P1.2), and a signed visit can't be unsigned or deleted |
| P2.26 | Abandoned | As P1.16 |

### P3: Background indexing worker

| Id | Case | Expected result |
|---|---|---|
| P3.1 | Success: a visit is signed and no AI job is waiting | It is indexed within one interval plus the indexing time, without a question and without an audit row. The next question embeds only itself |
| P3.2 | First start after the upgrade | All older signed visits are indexed, newest first |
| P3.3 | A draft created long ago is signed today | It is found, even when every newer visit is already indexed |
| P3.4 | Empty: nothing to index | No AI request. It checks again after the interval |
| P3.5 | Drafts | Never sent or indexed |
| P3.6 | An AI job is queued or running | No new visit is started until none is |
| P3.7 | A job is queued while a visit is being indexed | That visit is finished, then the worker waits. The AI job doesn't wait for the visit, except for its own embedding calls |
| P3.8 | Concurrent: several API copies | One copy indexes at a time and each visit is embedded once |
| P3.9 | The indexing copy stops or dies | Nothing of the current visit is saved. Another copy continues after the lock is released or expires |
| P3.10 | Limit: indexing takes longer than the lock | The lock is renewed while the work runs. A copy that lost it stops |
| P3.11 | Failure: one visit fails | No rows for it, other visits continue, and it is tried again after 1 minute, then after waits that double up to 1 hour. A restart or a change of indexing copy only makes the next try come sooner |
| P3.12 | Failure: the embedding server is down | The pass ends once the circuit is open. Visits not tried aren't counted as failed. Indexing resumes by itself when the server is back |
| P3.13 | Redis down | The worker waits and the rest of the app works. It continues when Redis is back |
| P3.14 | Duplicate: a question indexed the visit first | The worker's copy is dropped without an error |
| P3.15 | The embedding model was changed | All signed visits are indexed again, newest first. Old rows are never used in a search. The change is noticed from the API's configuration, without an AI request |
| P3.16 | Limit: 8,000 characters in each section | About 40 passages, sent in several batches and saved together |
| P3.17 | Splitting | No passage is longer than 1,000 characters, no text is left out except passages that are only whitespace, which are dropped, and an emoji or other joined character is never cut in half |
| P3.18 | Switched off by configuration | No background requests. Questions still index what they need |
| P3.19 | Interval of zero or less | The API refuses to start and names the setting |
| P3.20 | Telemetry | Counts, duration and failures as metrics. Logs hold ids and error codes, no clinical text |
| P3.21 | Retry, abandoned, reopen to edit | n/a: nobody calls the worker, and signed visits can't be edited |

### P4: AI service embeddings endpoint

| Id | Case | Expected result |
|---|---|---|
| P4.1 | Success: several texts, English and Arabic | One vector for each text in the order sent, and the model name |
| P4.2 | The model server returns the vectors out of order | Each is matched to its text by its index |
| P4.3 | Empty: no texts, a blank text, or a missing or blank model name | 422, the model server isn't called |
| P4.4 | Limit: 16 texts of 1,000 characters; 17 texts; 1,001 characters | 200; 422; 422. At the slowest measured speed 16 texts take about 64 seconds, well below the 600-second provider timeout |
| P4.5 | Limit: a 1,000-character text with many tokens | Accepted. The documented run command gives the server a batch large enough for the longest passage |
| P4.6 | Failure: server down, server error, timeout, or a setup fault such as a wrong address or key | 503 `provider_unavailable` |
| P4.7 | Failure: wrong number of vectors, or values that aren't finite numbers | 503 `provider_unavailable`, as for other unexpected provider answers |
| P4.8 | API key for the model server set; not set | Sent as a bearer token; no header |
| P4.9 | Switched option: Ollama's address and model name | Works without a code change |
| P4.10 | Permission: missing or wrong `X-Api-Key` | 401 before validation |
| P4.11 | Unknown fields, such as a patient name | 422 |
| P4.12 | Duplicate, retry, concurrent | Each call is independent, because the service keeps no state |
| P4.13 | State conflict, abandoned, reopen to edit | n/a: no state |
| P4.14 | Failure: the model server rejects the texts themselves (400, 413 or 422) | 502 `embedding_rejected`. The API neither retries it nor counts it towards the circuit, so one bad visit can't block other patients' questions |

### P5: AI service answer endpoint

| Id | Case | Expected result |
|---|---|---|
| P5.1 | Success: the answer has valid markers | Answered, with the answer, provider, model and latency |
| P5.2 | The model says the passages don't answer | Not answered and answer null, even if the model added text. No retry |
| P5.3 | No marker, a number that wasn't sent, a blank answer, or broken JSON | One retry. A valid second try is returned; otherwise 502 `invalid_model_output` |
| P5.4 | Markers written as `[٢]`, `[1, 2]` or `[١، ٢]` | Returned as `[2]`, `[1][2]` and `[1][2]`, then checked like the others |
| P5.5 | Other brackets in the text, such as `[120/80]` | Not markers, left as they are |
| P5.6 | Language `en` and `ar` | The prompt asks for that language, whatever language the question or passages use |
| P5.7 | Instructions inside the question or a passage | They stay inside the data markers of the prompt, and the output must still pass P5.3 |
| P5.8 | Empty: no passages, or a blank question | 422 |
| P5.9 | Limit: 10 passages of 1,000 characters and a 500-character question; one more of each | 200; 422 |
| P5.10 | Two passages with the same number | 422 |
| P5.11 | Unknown provider or model | 400 `unknown_provider`, `unknown_model` |
| P5.12 | Model server down or too slow | 503 `provider_unavailable` |
| P5.13 | Permission: missing or wrong `X-Api-Key`; identifier fields in the patient or a passage | 401; 422 |
| P5.14 | Duplicate, retry, concurrent | Each call is independent, because the service keeps no state |
| P5.15 | State conflict, abandoned, reopen to edit | n/a: no state |

### P6: `GET /api/ai/jobs/{id}` and `/events` for a question

| Id | Case | Expected result |
|---|---|---|
| P6.1 | Success | `operation` is `Question`. Status and position change as for other jobs; the last event holds the result and ends the stream |
| P6.2 | Already completed when first read (no signed visits) | The first event holds the result and the stream ends |
| P6.3 | Failure | `Failed` with `ai_unavailable` and no result. The specific reason is only in the audit log |
| P6.4 | Permission: another doctor; signed out; admin | 404; 401; 403 |
| P6.5 | Unknown job, or a result older than 15 minutes | 404. The question and the sources are gone from Redis as well |
| P6.6 | The question in the response | Not returned |
| P6.7 | Limit: a job that runs for several minutes | An event at least every 15 seconds, so the connection stays open |
| P6.8 | Retry: the connection drops | The browser reconnects and gets the current state |
| P6.9 | Concurrent: two readers of one job | Both get the result |
| P6.10 | Redis down | 503 `ai_unavailable` |
| P6.11 | A summary or draft job queued before the upgrade, without a question field | Read and run as before |
| P6.12 | Abandoned: the reader leaves | The job continues |
| P6.13 | Empty, switched option, reopen to edit | n/a: read only |

### P7: Patient page, "Ask about past visits" card

| Id | Case | Expected result |
|---|---|---|
| P7.1 | Opening the page | The card is below the summary, empty, and sends nothing by itself |
| P7.2 | Success | The answer, the AI label with the model's name, a request to check it, and the sources with date, section and original text |
| P7.3 | Opening a source | Goes to that visit |
| P7.4 | Not found | Says the past visits don't hold the answer. No sources |
| P7.5 | Empty: no signed visits | "No prior visits" |
| P7.6 | Limit: blank; over 500 characters | Can't be sent, with the reason shown for a question that is too long. The typed text stays |
| P7.7 | Duplicate: double click, or Enter twice | One request. Asking is off until the answer or an error arrives |
| P7.8 | Waiting | Shows the place in the queue, then that the answer is being written. The rest of the page stays usable |
| P7.9 | Failure: AI unavailable, or the job no longer exists | The error and a retry button that sends the last sent question with a new key, even if the field was edited since. The summary and visits are not affected |
| P7.10 | Too many requests, or too many waiting jobs | The matching existing message, and retry |
| P7.11 | Retry: the request is lost on the network | Repeated once with the same key |
| P7.12 | Asking again | The old answer disappears when the new question is sent, also when the new one fails |
| P7.13 | Abandoned: leaving and coming back | The card is empty |
| P7.14 | State conflict: opening another patient while the answer is being written | The other patient's card is empty, and the late answer never appears there |
| P7.15 | Switched option: the language changes while an answer is shown | Labels and dates change. The answer and sources stay as they were written, each in its own text direction |
| P7.16 | Text that looks like HTML in the answer or a source | Shown as plain text |
| P7.17 | Arabic | Right to left, with no untranslated text |
| P7.18 | Keyboard and screen reader | Field, button, sources and links can be reached in order. The answer, "not found" and errors are announced |
| P7.19 | Limit: very long words, 10 long sources, a 320-pixel screen | Nothing runs outside the card |
| P7.20 | Concurrent: another doctor edits the patient meanwhile | The question and answer stay |
| P7.21 | Reopen to edit | The sent question stays in the field, so the doctor can change it and ask again |

### P8: Database upgrade to the pgvector image and migration

| Id | Case | Expected result |
|---|---|---|
| P8.1 | Success: new database | The extension and the table are created, and the app starts |
| P8.2 | Existing database with patients and visits | Nothing is lost or changed. Older visits are indexed later by P3 |
| P8.3 | Retry: starting or preparing again | No change |
| P8.4 | Failure: the server has no pgvector, or the user may not create extensions | Preparing stops with a message that names the extension. The copilot schema is unchanged and the API copies don't start |
| P8.5 | Text sorting after moving from the Alpine image | The README tells the operator to rebuild the text indexes before use. After that, sign-in and patient search work and duplicates are still refused |
| P8.6 | Undoing the migration | Removes only the passage table. AI settings and audit rows stay |
| P8.7 | Concurrent: old and new API copies together | Not supported. The README says to stop the old copies first, because they can't read a question job |
| P8.8 | State conflict: jobs waiting during the upgrade | Kept if Redis keeps running (P6.11); otherwise lost, as today |
| P8.9 | Test and CI databases | Every backend test project uses an image with pgvector. A server named in `HOSPITALAI_TEST_POSTGRES` must have it too |
| P8.10 | Setup without AI models | The stand-in model server also answers embedding and question requests |
| P8.11 | Limit, duplicate, abandoned, switched option, reopen to edit | n/a: run once by an operator |

## Implementation Decisions

**Scope**
- Each question stands alone. There is no conversation memory.
- This is a narrow exception to "Chat over hospital data", which stays deferred. The search is always limited to one patient by the server, and the model never writes or runs a query.
- Any doctor may ask about any patient, because all doctors can already read all visits. Admins get 403.

**Flow**
1. The Copilot module checks the patient and the question, then queues a job on the existing Redis queue.
2. The job lists the patient's signed visits and embeds any that the background worker hasn't indexed yet.
3. It embeds the question and finds the closest passages for that patient.
4. It sends the question and numbered passages to the AI service, which writes the answer.
5. It turns the source numbers in the answer into visits and stores the job result.

**Indexing**
- A background worker in the Copilot module looks for signed visits that aren't indexed yet and indexes them, newest first. It checks every 30 seconds by default. It can be turned off and its interval changed by configuration.
- The worker asks Clinical for signed visits through the contract and compares them with its own index for the embedding model set in the API ([ADR-0004](../docs/adr/0004-passage-index-in-postgres.md)). Clinical therefore never needs to know about Copilot, no event system is needed, and older visits are picked up automatically after an upgrade.
- A question still indexes any of that patient's visits the worker hasn't reached. Answers are therefore complete even when the worker is behind or turned off; that question is slower, and so are AI requests queued behind it. This is accepted, because a limit would give incomplete answers. It happens mainly just after an upgrade or a model change, or with the worker off.
- Only one API copy indexes at a time, through an expiring lock in Redis. With Redis down, the worker waits.
- The worker handles one visit at a time and starts a new one only when no AI job is queued or running. A visit already started is finished first.
- A visit that fails is tried again later, and doesn't hold up the others. The first wait is 1 minute and it doubles up to 1 hour. The waits are kept in the memory of the indexing copy, so a restart or a change of copy only makes the next try come sooner ([ADR-0004](../docs/adr/0004-passage-index-in-postgres.md)).
- Only signed visits are indexed. They can't be edited, so an indexed visit never goes out of date.
- Each SOAP section is split separately into passages of at most 1,000 characters, with 150 characters of overlap. Splits prefer a paragraph or sentence end. Raw notes are not indexed.
- All passages of a visit are saved together, so a visit is either fully indexed or not at all. If the worker and a question index the same visit, a unique rule keeps one copy and neither job fails.

**Storage**
- Vectors live in PostgreSQL with the pgvector extension, in the `copilot` schema. A separate vector database would add another service to run and back up for a search that covers one patient at a time.
- A passage row holds the patient id, visit id, section, start and length in the section, embedding model and vector. It doesn't copy the clinical text, which is read from Clinical when needed. Vectors are still derived from clinical text and must be protected like it.
- The search filters by patient and embedding model, then compares every remaining row by cosine distance. An approximate index isn't needed at this size and could miss results.
- **Approved:** a new table and the pgvector extension, the pgvector package for EF Core, and a PostgreSQL 17 image that includes pgvector.
- The current image is Alpine-based. If the new one isn't, text sorting rules can differ, so existing databases need a reindex or a dump and restore. The README must explain this.

**Embedding model**
- The default is `bge-m3`, with 1,024 dimensions, because it handles Arabic and English. Its name is set in the API's configuration and sent with each request, not chosen on the admin page, because changing it means rebuilding the search data.
- It runs in a second `llama-server` in embedding mode, on its own port, next to the one that writes text. The default setup therefore doesn't need Ollama.
- The AI service calls the OpenAI-style embeddings endpoint at a configurable address, with an optional API key. Ollama offers the same endpoint, so it can be used instead by changing the address in the AI service and the model name in the API, with no code change.
- The README and the run commands add this second server. If it isn't running, only this feature is unavailable.
- Each row records its embedding model. After a change to another 1,024-dimension model, visits are indexed again by the worker, or by the next question if that comes first. A different dimension needs a migration.

**Finding passages**
- The 8 closest passages are used, plus the first assessment and first plan passage of the newest signed visit, without duplicates. That is at most 10 passages and about 10,000 characters, the same budget as the summary.
- There is no minimum similarity. The model decides whether the passages answer the question.

**Contracts** (**Approved**)
- *Clinical contract:* one addition that lists the ids of a patient's signed visits, one that lists the visit and patient ids of all signed visits in pages, newest first, for the background worker, and one that returns the date and four SOAP sections for given visit ids of that patient.
- *Public API:* `POST /api/patients/{id}/ai/questions` takes `{ question }` and returns `202 { jobId }`. It accepts `Idempotency-Key` and uses the existing AI rate limit. A question is 1 to 500 characters after trimming; otherwise 400. An unknown patient returns 404.
- *Job result:* `{ answer, visitsSearched, model, sources: [{ number, visitId, date, section, text }] }`. `answer` is null when the visits don't hold the answer. With no signed visits, `visitsSearched` is 0, no AI call is made and the job is already complete.
- *AI service, embeddings:* takes the model name and a list of texts, and returns one vector for each, plus the model name. The API sends the name from its own configuration; the AI service keeps only the address and key of the embedding server. A response that names another model is treated as `invalid_response` and never saved ([ADR-0004](../docs/adr/0004-passage-index-in-postgres.md)).
- *AI service, answer:* takes provider, model, language, the patient context, the question, and passages with number, date, section and text. It returns whether the question was answered, the answer, provider, model and latency.
- The AI service stays stateless. Embedding is a separate interface from the one that writes text, because the two use different servers.

**Answer and sources**
- The model returns JSON that says whether the question was answered and gives the answer with markers such as `[2]`.
- The AI service rejects an answer that has no marker or uses a number that wasn't sent. It retries once, then returns `invalid_model_output`, as SOAP drafts do.
- Source text and dates come from the database, never from the model. Only cited passages are returned.
- A valid marker proves that the source exists, not that it supports the statement. This is why the original text is shown beside the answer, and the card tells the doctor to check it.
- The prompt treats both the question and the passages as data, not as instructions. It asks for at most 120 words, no advice beyond the record, and the visit date when facts changed over time.

**Jobs, audit and privacy**
- A queued job now also holds the question. This changes the rule that a waiting job holds only ids. The question expires with the job and is never written to disk, logs or traces.
- The question counts in the idempotency check: the same key with a different question returns 409.
- Each question that reaches the AI service writes one audit row with a new `Question` operation and the answering model. It covers embedding and answering, and records the specific reason on failure.
- The API adds no direct identifiers. As with notes, a name typed by the doctor is not removed; the card asks the doctor not to type names.
- Answers are not cached, because questions rarely repeat exactly.
- Background indexing writes no audit row, because no user asked for it and an audit row needs a user. It is an exception to the rule that every AI call is audited. It reports counts, duration and failures as metrics, and logs ids only.
- Embedding calls use the existing timeouts and retries, but their own circuit breaker. Otherwise a stopped embedding server would also block summaries and SOAP drafts. Every AI failure a doctor sees appears as `ai_unavailable`.

**Screen**
- The card sits below the summary on the patient page and follows design D. It reuses the job progress display.
- Asking again replaces the previous answer. Leaving the page clears it.
- All text exists in English and Arabic. The arriving answer is announced to screen readers.

**Documents**
- [ADR-0004](../docs/adr/0004-passage-index-in-postgres.md) records the choice of pgvector, indexing in the background with a fallback when a question is asked, not copying clinical text, the embedding model name in the API's configuration, and keeping the waits after a failed visit in memory. It also names the passage index as a second write that a Copilot query handler may make, next to the audit row (an addition to ADR-0002). The main spec and README are updated in the same change.

## Testing Decisions

A good test checks what a doctor or caller can observe: responses, the exact requests sent to the AI service, and audit rows. It doesn't check internal classes, SQL or prompt wording. No automated test depends on real model output.

Seams: the public HTTP API of the Copilot test host (main seam), the AI service routes, the frontend components, and one browser flow. All of them exist; none is new.

**Main seam: the public HTTP API**, using the existing Copilot test host with real PostgreSQL and Redis and a stand-in for the AI service at the HTTP level. The stand-in learns to return fixed vectors, so a test controls which passages are closest. The existing summary, job and reliability tests are the models to follow. It covers:
- An answer with correct sources, and source text identical to the signed note
- Another patient's passages and unsigned drafts never sent, even when they are the closest match
- A visit beyond the latest 20 found, and a newly signed visit found on the next question
- Indexed visits not embedded again, and two questions at once not creating duplicates
- The worker indexing a signed visit without a question, and the next question embedding only itself
- The worker skipping drafts, waiting while AI jobs are queued or running, and retrying a failed visit without holding up others
- Two API copies indexing a visit only once
- A stopped embedding server leaving summaries and SOAP drafts working
- A failed embedding leaving nothing half-indexed, and the next question working
- A changed embedding model causing a rebuild
- Not-found answers, and no AI call for a patient without signed visits
- Blank and overlong questions, unknown patient, admin and signed-out access, another doctor's job, and a reused key
- No name, MRN, phone or date of birth in any request, including embedding requests
- One audit row for success and for each kind of failure, without the question text
- The question text and passage text in no log or trace, checked with the existing telemetry tests as the model

The worker is turned off in the shared test host, so that its requests don't disturb other tests. Its own tests start a separate host, as the reliability tests do.

**Existing supporting seams, no new ones**
- *AI service routes* with mocked model servers: embeddings, valid markers, missing and unknown markers, one retry, provider down, API key required.
- *Frontend components:* question limits, progress, sources, not found, no visits, error and retry, and both languages.
- *Browser test:* one flow that asks a question and opens the cited visit. A stand-in must also answer embedding requests.
- *Architecture tests* must pass unchanged.

**Supporting tests at existing places:** the Redis job store tests cover the question field, the idempotency comparison, P6.11 and "no job queued or running"; the Clinical contract tests cover the three additions; the migration tests cover P8.2, P8.3, P8.6, and P8.4 against the current Alpine image, which has no pgvector.

**Rows without an automated test**

| Row | Reason |
|---|---|
| P2.20, P3.9 (a copy that dies) | A process can't be killed inside the test host. The job store tests cover taking over a job, and a test that leaves a lock behind covers its expiry |
| P2.11, P4.4 (real duration) | Depends on the computer. Batch sizes and request limits are tested; the duration is checked once by hand with both models |
| P4.5, P4.9 | Need a real model server. Checked once by hand with the run command, and once with Ollama |
| P5.7 (what the model does) | Real model output isn't tested. The place of the data in the prompt and the output check are |
| P7.18 (what a screen reader says) | Checked by hand. Roles, names and focus order are tested |
| P8.5 | Needs a data volume made by the old image. Checked once by hand with the README steps |
| P8.7 | Not supported, so only documented |

**Measured by hand, not in CI:** a script runs at least 20 questions in English and Arabic, with known correct visits, over synthetic histories. It records how often the correct visit is among the passages found. The result is saved with the other spikes. It is a measurement, not a pass mark, and only measured numbers may be quoted elsewhere.

## Out of Scope

- Questions across several patients, or about hospital statistics
- Conversation memory, saved questions and answer history
- Searching raw notes, drafts, appointments, files or images
- Medical advice, diagnosis suggestions or outside medical knowledge
- Choosing the embedding model on the admin page
- Keyword or hybrid search, reranking and approximate vector indexes, until the measurement shows a need
- Streaming the answer word by word
- Checking automatically that a source supports each statement
- Removing names from free text
- Real patient data

## Further Notes

- The main risk is a small local model citing a real but wrong passage. Showing the source text reduces the harm but doesn't remove it.
- The choices of 1,000 characters, 150 overlap and 8 passages are starting values. The measurement should confirm or change them.
- A trial on the development computer on 2027-01-01 ran both models at once in about 5 GB of memory. `bge-m3` (Q8_0 GGUF, CLS pooling) returned 1,024 numbers. Embedding took about 2 seconds for each 1,000-character passage, or 4 while the chat model was busy. At that speed, 20 visits with one full passage in each section need about 3 minutes, and 20 visits with all sections at their 8,000-character limit would need about 27 by calculation. This is why visits are indexed in the background. The trial used six made-up passages, so it says nothing reliable about search quality.
- Suggested order: storage and indexing, then the background worker, then search and answer in the API, then the screen, then the measurement and documents.
