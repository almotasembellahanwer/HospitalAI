# HospitalAI

A hospital system where AI helps doctors with paperwork. When a doctor opens a patient, the AI summarizes the medical history. After a visit, it turns rough notes into a structured SOAP note. The doctor edits and signs it, and nothing the AI writes is saved on its own.

The AI model runs on your own computer, so clinical text is not sent to an outside service. The screens work in English and Arabic.

![A patient page with an AI summary of the history](docs/screenshots/patient-en.png)

| AI draft from rough notes | The same app in Arabic |
|---|---|
| ![A visit note drafted by AI](docs/screenshots/visit-draft-en.png) | ![A patient page in Arabic](docs/screenshots/patient-ar.png) |

> This is a portfolio project with made-up patients. The small model makes mistakes, so every draft needs a doctor's review. Do not use it with real patient information.

## Architecture

```mermaid
flowchart LR
    browser[Browser<br/>React, TypeScript] --> nginx[Nginx<br/>load balancer]
    nginx --> api1[API copy 1]
    nginx --> api2[API copy 2]
    nginx --> api3[API copy 3]
    subgraph api [ASP.NET Core, .NET 10]
        api1
        api2
        api3
    end
    api --> postgres[(PostgreSQL)]
    api --> redis[(Redis<br/>job queue, cache, limits)]
    api --> ai[AI service<br/>Python, FastAPI]
    ai --> model[Qwen3.5 4B<br/>llama-server or Ollama]
```

The API is a modular monolith with four modules: Identity, Patients, Clinical and Copilot. Each has its own database schema, and tests fail if one module uses another's internals.

## What it handles

| Problem | Solution |
|---|---|
| An AI answer takes a minute or more | It runs as a background job in a Redis queue, and the browser shows live progress |
| A server stops during an AI job | Another copy takes the job over |
| The same summary is opened again | It comes from a cache until the patient's record changes |
| One user sends too many requests | Limits are shared by all API copies, and are stricter for AI and sign-in |
| An API copy crashes | Nginx sends reads to another one: 450 of 450 succeeded while copies were stopped nine times |
| The AI service is down | Short outages are retried, longer ones stop the calls for 30 seconds, and the rest of the app keeps working |
| Finding out why something is slow | One trace follows a request from the click through the queue to the model |
| Patient privacy | The app never adds a name, record number, phone number or date of birth to an AI request. It does not remove a name the doctor types into a note |

On one laptop, three API copies handled about 1,400 requests per second, about twice as many as one copy. See [how it was measured](docs/load-tests.md).

## Run it
You need Docker. For real AI answers you also need [Unsloth Studio](https://unsloth.ai), which includes the `llama-server` program.

1. Copy `.env.example` to `.env` and replace every `change-me`. Use only letters and digits for the database password. Set `SEED_DEMO_DATA=true` to get four made-up patients.
2. Start the model. The first time, this downloads 2.6 GB.
   ```bash
   llama-server -hf unsloth/Qwen3.5-4B-GGUF:Q4_K_M --alias unsloth/Qwen3.5-4B-GGUF --no-mmproj --port 8081 -c 8192 -np 1
   ```
   On Windows, `llama-server.exe` is in `%USERPROFILE%\.unsloth\llama.cpp\build\bin\Release`.
3. Start everything else:
   ```bash
   docker compose -f docker-compose.yml -f docker-compose.prod.yml up -d --build
   ```
4. Open http://localhost:8088 and sign in as `doctor@hospital.local` with your `SEED_DOCTOR_PASSWORD`.

**To look around without the model**, skip step 2 and add `-f docker-compose.e2e.yml` before `up`. AI answers are then placeholder text.

This setup uses plain HTTP, so it is reachable only from your computer. Add HTTPS before opening it to others.

### Monitoring
Add `-f docker-compose.monitoring.yml` before `up` and open Grafana at http://localhost:3000.

### Load test
```bash
docker compose -f docker-compose.yml -f docker-compose.prod.yml -f load-tests/docker-compose.load.yml up -d --build
docker compose -f docker-compose.yml -f docker-compose.prod.yml -f load-tests/docker-compose.load.yml run --rm k6
```
This adds up to 200 made-up patients to the database.

## Develop
You also need the .NET 10 SDK, `uv` and Node.js. This uses a separate database from the Docker setup above.

```bash
docker compose up -d   # PostgreSQL and Redis

# Once: secrets for the API (use the Postgres password from .env and any long random AI key)
cd backend/src/Bootstrapper/HospitalAI.Host
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=hospitalai;Username=hospitalai;Password=<password>"
dotnet user-secrets set "Seed:AdminPassword" "<password>"
dotnet user-secrets set "Seed:DoctorPassword" "<password>"
dotnet user-secrets set "AiService:ApiKey" "<ai key>"
```

Start the model as in step 2 above. Then run each of these in its own terminal, from the repo root:

```bash
cd ai-service && API_KEY="<ai key>" uv run uvicorn app.main:app --port 8000
cd backend && dotnet run --project src/Bootstrapper/HospitalAI.Host
cd frontend && npm install && npm run dev
```

In PowerShell, set the key first with `$env:API_KEY="<ai key>"`. Open http://localhost:5173.

To use Ollama instead, install a model there and select it on the AI settings page, signed in as an admin.

## Tests
GitHub runs all of these on every push, including the browser test with a stand-in for the model.

| Tests | Command |
|---|---|
| Backend (starts PostgreSQL and Redis in Docker) | `cd backend && dotnet test --solution HospitalAI.slnx` |
| AI service | `cd ai-service && uv run pytest` |
| Frontend | `cd frontend && npm test` |
| Browser, against the Docker setup with demo data | `cd frontend && E2E_DOCTOR_PASSWORD="<password>" E2E_ADMIN_PASSWORD="<password>" npm run e2e` |

The browser tests need Chromium once: `npx playwright install chromium`. Each run adds a patient and visits to the demo data, and switches the AI model for a moment before restoring it.

`design.spec.ts` checks the look of every page at several widths, in both languages. It uses made-up answers, so it also works without Docker: run `npm run build`, start `npm run preview`, then `E2E_URL=http://localhost:4173 npx playwright test design`.

## Not built yet
Appointments and user management.

## Fonts
[Poppins](frontend/src/assets/fonts/OFL-Poppins.txt) and [Tajawal](frontend/src/assets/fonts/OFL-Tajawal.txt), under the SIL Open Font License 1.1. The app serves them itself.

More detail: [specification](SPEC.md), [design decisions](docs/adr), [model comparison](docs/spikes).
