# HospitalAI

A hospital management system with an AI doctor copilot. A doctor gets an AI summary of a patient's history and turns typed rough notes into a structured SOAP note to edit and sign. The UI is in English and Arabic.

> Status: V1 under construction. See [SPEC.md](SPEC.md) and [tasks/plan.md](tasks/plan.md).

## Stack
- **Backend:** .NET 10 modular monolith (Clean Architecture per module, CQRS in code), PostgreSQL
- **AI service:** Python + FastAPI, local LLM via Ollama (`qwen2.5:7b`), swappable providers
- **Frontend:** React 19 + TypeScript, Tailwind, shadcn/ui, English/Arabic (RTL)

## Quick start
Full setup instructions arrive with T26. For now:

```bash
cp .env.example .env   # then edit the values
docker compose up -d   # PostgreSQL
```

All data is synthetic. Do not use with real patient information.
