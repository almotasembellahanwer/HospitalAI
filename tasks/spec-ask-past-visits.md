# Spec: Ask about past visits

Status: approved 2027-01-01, including the "Ask first" changes to the database, package and contracts, the extra Clinical contract list for the background worker, and no audit row for background indexing.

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
- The worker asks Clinical for signed visits through the contract and compares them with its own index. Clinical therefore never needs to know about Copilot, no event system is needed, and older visits are picked up automatically after an upgrade.
- A question still indexes any of that patient's visits the worker hasn't reached. Answers are therefore complete even when the worker is behind or turned off; only that question is slower.
- Only one API copy indexes at a time, through an expiring lock in Redis. With Redis down, the worker waits.
- The worker handles one visit at a time and starts a new one only when no AI job is queued or running. A visit already started is finished first.
- A visit that fails is tried again later, with growing waits, and doesn't hold up the others.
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
- The default is `bge-m3`, with 1,024 dimensions, because it handles Arabic and English. It is set by configuration, not on the admin page, because changing it means rebuilding the search data.
- It runs in a second `llama-server` in embedding mode, on its own port, next to the one that writes text. The default setup therefore doesn't need Ollama.
- The AI service calls the OpenAI-style embeddings endpoint at a configurable address, with an optional API key. Ollama offers the same endpoint, so it can be used instead by changing the address and model name, with no code change.
- The README and the run commands add this second server. If it isn't running, only this feature is unavailable.
- Each row records its embedding model. After a change to another 1,024-dimension model, visits are indexed again on the next question. A different dimension needs a migration.

**Finding passages**
- The 8 closest passages are used, plus the first assessment and first plan passage of the newest signed visit, without duplicates. That is at most 10 passages and about 10,000 characters, the same budget as the summary.
- There is no minimum similarity. The model decides whether the passages answer the question.

**Contracts** (**Approved**)
- *Clinical contract:* one addition that lists the ids of a patient's signed visits, one that lists the visit and patient ids of all signed visits in pages, newest first, for the background worker, and one that returns the date and four SOAP sections for given visit ids of that patient.
- *Public API:* `POST /api/patients/{id}/ai/questions` takes `{ question }` and returns `202 { jobId }`. It accepts `Idempotency-Key` and uses the existing AI rate limit. A question is 1 to 500 characters after trimming; otherwise 400. An unknown patient returns 404.
- *Job result:* `{ answer, visitsSearched, model, sources: [{ number, visitId, date, section, text }] }`. `answer` is null when the visits don't hold the answer. With no signed visits, `visitsSearched` is 0, no AI call is made and the job is already complete.
- *AI service, embeddings:* takes a list of texts and returns one vector for each, plus the model name.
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
- An ADR records the choice of pgvector, indexing in the background with a fallback when a question is asked, and not copying clinical text. The main spec and README are updated in the same change.

## Testing Decisions

A good test checks what a doctor or caller can observe: responses, the exact requests sent to the AI service, and audit rows. It doesn't check internal classes, SQL or prompt wording. No automated test depends on real model output.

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

The worker is turned off in the shared test host, so that its requests don't disturb other tests. Its own tests start a separate host, as the reliability tests do.

**Existing supporting seams, no new ones**
- *AI service routes* with mocked model servers: embeddings, valid markers, missing and unknown markers, one retry, provider down, API key required.
- *Frontend components:* question limits, progress, sources, not found, no visits, error and retry, and both languages.
- *Browser test:* one flow that asks a question and opens the cited visit. A stand-in must also answer embedding requests.
- *Architecture tests* must pass unchanged.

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
- A trial on the development computer on 2027-01-01 ran both models at once in about 5 GB of memory. `bge-m3` (Q8_0 GGUF, CLS pooling) returned 1,024 numbers. Embedding took about 2 seconds for each 1,000-character passage, or 4 while the chat model was busy. At that speed, 20 visits with full-length sections need up to about 3 minutes, which is why visits are indexed in the background. The trial used six made-up passages, so it says nothing reliable about search quality.
- Suggested order: storage and indexing, then the background worker, then search and answer in the API, then the screen, then the measurement and documents.
