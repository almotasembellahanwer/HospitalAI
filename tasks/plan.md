# Implementation Plan: HospitalAI V1 (Doctor Copilot)

Source spec: [SPEC.md](../SPEC.md) · Tasks: [todo.md](todo.md)

## Overview
Build the V1 demo flow end to end: a doctor logs in, opens a patient, gets an AI history summary, types rough notes, gets a SOAP draft, edits it and signs it, and an admin can switch the model at runtime. The system is a .NET 10 modular monolith (identity, patients, clinical, copilot), a stateless FastAPI AI service on Ollama `qwen2.5:7b`, and a bilingual (EN/AR, RTL) React SPA.

> **2026-12-27:** production features now come before the remaining UI tasks. See the production track in [todo.md](todo.md) and ADR-0003.

## Architecture Decisions
- **Modular monolith with Clean Architecture per module** (ADR-0001). Architecture tests land in the first module task, so boundaries are enforced from the start, not bolted on later.
- **CQRS in code** (ADR-0002), with hand-rolled handler interfaces and a validation decorator in the Shared Kernel.
- **The AI service is built in parallel with the .NET core.** The only coupling is the HTTP contract in SPEC.md, which is fixed up front.
- **The riskiest work comes first.** Whether qwen2.5:7b produces valid SOAP JSON in English *and* Arabic is the biggest unknown, so the SOAP endpoint (T7) and a manual prompt spike happen in Phase 1, before any clinical UI exists.
- **i18n and RTL are in the frontend skeleton.** Every later UI task adds translation keys in both languages as it goes.
- **Synthetic seed data grows with each module.** The full demo dataset (patients with ≥3 signed visits) lands before the copilot phase, which needs it.
- **Module scaffolding is mechanical.** Projects come from `dotnet new` and references from `dotnet sln`/`dotnet add reference`. The ~5-file limit counts hand-written files only.

## Task List

### Phase 1: Foundation (two parallel tracks)
**Track A: .NET + frontend**
- [ ] T1: Repo skeleton (gitignore, docker-compose, editorconfig, README stub)
- [ ] T2: Backend solution, Shared Kernel, Shared Infrastructure, and Host
- [ ] T3: Identity module scaffold: User, DbContext, migration, seed users
- [ ] T4: Auth endpoints (login, logout, me, language preference) + architecture tests
- [ ] T8: Frontend skeleton: Vite, Tailwind, shadcn, i18n EN/AR + RTL, router, query, API client
- [ ] T9: Login page, auth guard, app shell, language switcher

**Track B: AI service**
- [ ] T5: AI service skeleton: FastAPI, settings, API-key auth, health, tooling
- [ ] T6: Provider abstraction, OllamaProvider, `GET /v1/providers`
- [ ] T7: `POST /v1/notes/soap-draft` + manual qwen EN/AR prompt spike

### Checkpoint 1: Foundation
- [ ] `dotnet test`, `uv run pytest`, and `npm run test` all pass; builds and lint are clean
- [ ] A doctor and an admin can log in and out; the UI flips to Arabic/RTL and the choice persists
- [ ] A SOAP draft from qwen via curl is valid JSON in both languages (spike result recorded)
- [ ] Human review before Phase 2

### Phase 2: Clinical core
- [ ] T10: Patients module: create and get patient + `IPatientsModule` contract
- [ ] T11: Patients search, list, and update API
- [ ] T12: Patients UI: list, search, create/edit form, detail page
- [ ] T13: Clinical module: appointments API (book, list, status)
- [ ] T14: Appointments UI (doctor's day view + booking form)

### Checkpoint 2a
- [ ] All tests pass, architecture tests green
- [ ] A doctor can create a patient and book and complete an appointment, in both languages

- [ ] T15: Visit notes API: create draft, update, sign (409 when signed), list per patient
- [ ] T16: Visit note UI: editor, sign, read-only signed view, visit history on patient page
- [ ] T17: Full synthetic demo seed (≈10 patients, ≥3 signed visits each, EN and AR names)

### Checkpoint 2b: Clinical core
- [ ] Success criterion 3 (signing) passes
- [ ] The seeded demo data is visible after a fresh `dotnet run`
- [ ] Human review before Phase 3

### Phase 3: Copilot
- [ ] T18: `POST /v1/summaries/patient-history` in the AI service
- [ ] T19: Copilot module: AiSettings, audit log, `IAiClient` HTTP adapter, admin AI settings + providers API
- [ ] T20: Admin UI: AI model settings page
- [ ] T21: SOAP draft use case in .NET (de-identified context, audit, 503 handling, privacy test)
- [ ] T22: SOAP draft in the visit editor UI ("AI draft" badge, unavailable state)
- [ ] T23: History summary use case + UI (no-visits short-circuit)
- [ ] T24: Admin user management API + UI

### Checkpoint 3: Copilot
- [ ] Success criteria 1, 2, 4, 5, 6, 7, and 8 each have a passing automated test
- [ ] The manual demo works with qwen in EN and AR
- [ ] Human review before Phase 4

### Phase 4: Ship the demo
- [ ] T25: Playwright E2E for the full demo flow
- [ ] T26: README and a clean-clone setup check

### Checkpoint 4: Complete
- [ ] All 11 spec success criteria are met with evidence
- [ ] A clean clone reaches the demo with `docker compose up` plus three run commands
- [ ] Ready for review and portfolio publishing

## Parallelization
- **Parallel:** Track A (T1–T4, T8–T9) and Track B (T5–T7) in Phase 1, and T18 alongside T19/T20 in Phase 3.
- **Sequential:** module migrations (identity → patients → clinical → copilot), and anything that consumes a module's `Contracts` after that contract lands.
- **Contract first:** the .NET ↔ AI contract is frozen in SPEC.md. Changing it means asking first.

## Risks and Mitigations
| Risk | Impact | Mitigation |
|---|---|---|
| qwen2.5:7b returns invalid or poor SOAP JSON, especially in Arabic | High | Spike in T7. Use Ollama JSON-schema `format`, Pydantic validation, and one retry. Fallback: prompt the model in English and translate, or try another model (ask first). |
| Local LLM latency (CPU-only or low VRAM) makes the demo feel broken | Med | Measure in T7. Use a 170s timeout and a clear loading state. Streaming is deferred but noted. |
| 22-project solution scaffolding eats time and drifts in conventions | Med | Directory.Build.props and central packages in T2. Copy the first module's (Identity) structure exactly for the rest. |
| Module boundaries erode under pressure | Med | Architecture tests from T4 onward, running on every `dotnet test`. |
| RTL layout bugs pile up | Low | Logical CSS properties only, plus a missing-key test from T8. Check each UI task in Arabic. |
| Testcontainers is slow or flaky on Windows Docker | Low | One Postgres container per test assembly, reused across tests. |

## Open Questions
1. **Commits:** I'll commit after each task once its verification passes (one commit per task, on `main`). Do you want feature branches or PRs instead?
