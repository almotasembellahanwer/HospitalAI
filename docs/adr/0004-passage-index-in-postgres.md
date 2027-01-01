# ADR-0004: Search past visits with pgvector, indexed in the background

Status: accepted · Date: 2027-01-02

## Context
Doctors can ask a question about one patient's past visits, and the answer may use only that patient's signed visits. This needs a search by meaning in Arabic and English, so each visit is split into passages and each passage is turned into a vector by an embedding model. Three facts drive the design:
- Embedding one 1,000-character passage took about 2 seconds in a trial on the development computer, and about 4 while the chat model was busy. Embedding a long history when the doctor asks would be slow.
- A search covers one patient at a time, so it compares few rows.
- Visits belong to the `clinical` module, and modules don't read each other's tables (ADR-0001).

## Decision
- **Storage:** vectors live in PostgreSQL with the pgvector extension, in the `copilot` schema. A search filters by patient and embedding model, then compares every remaining row by cosine distance. There is no approximate index.
- **No copy of clinical text:** a passage row holds ids, the section, the position in the section, the embedding model and the vector. The text is read through the Clinical contract when needed.
- **Indexing:** a background worker in the Copilot module indexes signed visits, newest first, on one API instance at a time and only while no AI job is queued or running. A question first indexes any of that patient's visits the worker hasn't reached, so an answer never leaves out a visit.
- **Addition to ADR-0002:** the question's query handler may write to the passage index. This is the second write a Copilot query handler may make, next to the AI audit row. The index is derived data that can be rebuilt from the signed visits.
- **Embedding model name:** it is set in the API's configuration and sent with each embedding request. The AI service keeps only the server's address and key. The API therefore knows which visits are indexed for the current model before it makes a call. A response that names another model is rejected and never saved.
- **Waits after a failed visit:** the indexing instance keeps them in memory. The first wait is 1 minute, and it doubles up to 1 hour.

## Alternatives
- **A separate vector database:** another service to run and back up, for a search that covers one patient at a time.
- **Indexing only when a question is asked:** no worker, but the first question about a long history would take minutes.
- **Indexing through an event when a note is signed:** needs an event system, and visits signed before the upgrade would need a separate run.
- **The model name in both services:** the two settings can differ, and then the feature stops.
- **The model name only in the AI service:** needs another endpoint, or an extra embedding call to learn the name.
- **Waits in Redis or in a table:** survive a change of instance, but add shared state or a table to save at most an early retry.

## Consequences
- PostgreSQL needs an image that includes pgvector. If text sorting rules differ from the current image, existing databases need a reindex or a dump and restore.
- Vectors are derived from clinical text and must be protected like it.
- A question that first has to index many visits is slow, and AI requests queued behind it are slower too. This happens mainly just after an upgrade or a model change, or with the worker off.
- Changing to another model with 1,024 dimensions rebuilds the index by itself. A different dimension needs a migration.
- Changing the embedding model can need two settings: the name in the API and the server address in the AI service.
- A restart or a change of indexing instance forgets the waits, so a failed visit is only tried again sooner.

## Revisit when
Comparing every row of one patient is measurably too slow, a search must cover many patients, or questions often wait behind indexing.
