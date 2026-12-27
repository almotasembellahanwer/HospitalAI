# HospitalAI

A hospital management system with an AI doctor copilot. A doctor gets an AI summary of a patient's history and turns typed rough notes into a structured SOAP note to edit and sign. The UI is in English and Arabic.

> Status: V1 under construction. See [SPEC.md](SPEC.md) and [tasks/plan.md](tasks/plan.md).

## Stack
- **Backend:** .NET 10 modular monolith (Clean Architecture per module, CQRS in code), PostgreSQL
- **AI service:** Python + FastAPI, local LLM via Ollama (`qwen2.5:7b`), swappable providers
- **Frontend:** React 19 + TypeScript, Tailwind, shadcn/ui, English/Arabic (RTL)

## Quick start
You need Docker, the .NET 10 SDK, `uv`, Node.js, and Ollama with `qwen2.5:7b`.

```bash
cp .env.example .env   # then edit the values
docker compose up -d   # PostgreSQL

# Once: secrets for the API (use the Postgres password from .env and any long random AI key)
cd backend/src/Bootstrapper/HospitalAI.Host
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=hospitalai;Username=hospitalai;Password=<password>"
dotnet user-secrets set "Seed:AdminPassword" "<password>"
dotnet user-secrets set "Seed:DoctorPassword" "<password>"
dotnet user-secrets set "AiService:ApiKey" "<ai key>"
```

Then run each of these in its own terminal, from the repo root:

```bash
cd ai-service && API_KEY="<ai key>" uv run uvicorn app.main:app --port 8000
cd backend && dotnet run --project src/Bootstrapper/HospitalAI.Host
cd frontend && npm install && npm run dev
```

In PowerShell, set the key first with `$env:API_KEY="<ai key>"`. Open http://localhost:5173 and sign in as `doctor@hospital.local`. The first start adds four synthetic patients.

Backend tests start PostgreSQL in Docker. To use a server you already have, set `HOSPITALAI_TEST_POSTGRES` to its connection string.

All data is synthetic. Do not use with real patient information.
