# Statement of Intent: Hospital AI Copilot

Confirmed: 2026-11-14

## Outcome
A hospital management system with an AI doctor copilot, built in phases. Phase 1 is the copilot plus a minimal core.

## Users
- **Doctors**: get a summarized patient history and turn typed rough notes into a structured SOAP draft they can edit.
- **Admins**: choose the active AI provider and model from the admin dashboard.

## Why
A portfolio product now that may be sold later, and a way to learn Python/FastAPI.

## Phase 1 scope
- **Core (ASP.NET Core):** patients, appointments, visit notes, auth and roles.
- **AI service (Python/FastAPI):** history summaries and SOAP note drafts, behind a provider interface.
- **Frontend:** React.
- **Admin settings:** pick the provider and model without code changes. Ollama local models for now, Claude API later.

## Success
An end-to-end demo works:
1. Open a patient and see the AI history summary.
2. Type rough notes and get a SOAP draft.
3. Edit the draft and save it.
4. An admin switches the model, and the next request uses the new one.

## Constraints
- Synthetic data only.
- The AI only drafts. The doctor always confirms.
- Auth and roles are in from day one.
- Local LLM through Ollama for now.

## Out of scope (phase 1)
Voice input, triage, operations forecasting, chat over hospital data, billing, pharmacy, labs, beds, real patient data, HIPAA certification, and wiring up the Claude API.

## Future phases
- Triage (symptom-based urgency and department suggestion)
- Operations forecasting (beds, no-shows, staffing)
- Natural-language chat over hospital data
- Voice consultation transcription
- Full HMS core: billing, pharmacy, labs, beds, staff
