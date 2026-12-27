# HospitalAI

A hospital management system with an AI doctor copilot. A doctor gets an AI summary of a patient's history and turns typed rough notes into a structured SOAP note to edit and sign. The UI is in English and Arabic.

> Status: V1 under construction. See [SPEC.md](SPEC.md) and [tasks/plan.md](tasks/plan.md).

## Stack
- **Backend:** .NET 10 modular monolith (Clean Architecture per module, CQRS in code), PostgreSQL, Redis for background AI jobs, caching and rate limits
- **AI service:** Python + FastAPI, local LLM from Unsloth (Qwen3.5 4B) or Ollama, swappable at runtime
- **Frontend:** React 19 + TypeScript, Tailwind, shadcn/ui, English/Arabic (RTL)

## Quick start
You need Docker, the .NET 10 SDK, `uv`, Node.js, and [Unsloth Studio](https://unsloth.ai), which includes the `llama-server` program that runs the model.

```bash
cp .env.example .env   # then edit the values
docker compose up -d   # PostgreSQL and Redis

# Once: secrets for the API (use the Postgres password from .env and any long random AI key)
cd backend/src/Bootstrapper/HospitalAI.Host
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=hospitalai;Username=hospitalai;Password=<password>"
dotnet user-secrets set "Seed:AdminPassword" "<password>"
dotnet user-secrets set "Seed:DoctorPassword" "<password>"
dotnet user-secrets set "AiService:ApiKey" "<ai key>"
```

Then run each of these in its own terminal, from the repo root:

```bash
llama-server -hf unsloth/Qwen3.5-4B-GGUF:Q4_K_M --alias unsloth/Qwen3.5-4B-GGUF --no-mmproj --port 8081 -c 8192 -np 1
cd ai-service && API_KEY="<ai key>" uv run uvicorn app.main:app --port 8000
cd backend && dotnet run --project src/Bootstrapper/HospitalAI.Host
cd frontend && npm install && npm run dev
```

The first command downloads the model (2.6 GB) the first time. On Windows, Unsloth Studio puts `llama-server.exe` in `%USERPROFILE%\.unsloth\llama.cpp\build\bin\Release`.

To use Ollama instead, install a model there and select it with `PUT /api/admin/ai/settings`, signed in as an admin.

In PowerShell, set the key first with `$env:API_KEY="<ai key>"`. Open http://localhost:5173 and sign in as `doctor@hospital.local`. The first start adds four synthetic patients.

## Run everything in Docker
This starts Nginx, three copies of the API, the AI service, PostgreSQL and Redis. Only the model server runs outside Docker, so start it first with the `llama-server` command above. Fill in the passwords in `.env` (letters and digits only for the database), then:

```bash
docker compose -f docker-compose.yml -f docker-compose.prod.yml up -d --build
```

Open http://localhost:8088. Set `API_COPIES` in `.env` to change the number of API copies. This setup has its own database, separate from the development one. It uses plain HTTP, so it is reachable only from this computer; add HTTPS before opening it to others.

### Monitoring
Add `-f docker-compose.monitoring.yml` before `up` and open Grafana at http://localhost:3000 to see request traces and metrics. An AI request shows as one trace, from the click through the queue to the model.

### Load test
```bash
docker compose -f docker-compose.yml -f docker-compose.prod.yml -f load-tests/docker-compose.load.yml up -d --build
docker compose -f docker-compose.yml -f docker-compose.prod.yml -f load-tests/docker-compose.load.yml run --rm k6
```

This adds up to 200 made-up patients to that database. On one laptop, three API copies handled about 1,400 requests per second, twice as many as one copy. See [the results](docs/load-tests.md).

## Tests
GitHub runs all tests on every push, then starts the full Docker setup and signs in through Nginx.

Backend tests start PostgreSQL and Redis in Docker. To use a PostgreSQL server you already have, set `HOSPITALAI_TEST_POSTGRES` to its connection string.

All data is synthetic. Do not use with real patient information.
