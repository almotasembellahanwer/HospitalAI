# Spec: HospitalAI — V1 (Phase 1: Doctor Copilot)

Status: approved. Production scope added 2026-12-27 (see Production Scope and ADR-0003).
Source intent: [docs/intent/hospital-ai-copilot.md](docs/intent/hospital-ai-copilot.md)

## Objective

A hospital management system with an AI doctor copilot. V1 delivers a minimal clinical core plus two AI features. The AI model can be switched at runtime from an admin page.

**Users**
- **Doctor:** manages patients and appointments, writes visit notes, uses AI features, and signs notes.
- **Admin:** manages users and selects the active AI provider and model.

**User stories**
1. As a doctor, I open a patient and see an AI-generated summary of their history, so I'm prepared in seconds.
2. As a doctor, I type rough notes during a visit and get a structured SOAP draft that I edit before signing.
3. As a doctor, I sign a note, after which it becomes read-only.
4. As an admin, I pick the active model from the models that are actually installed, and the next AI request uses it with no restart and no code change.
5. As an admin, I create doctor accounts.

## Architecture

```
React SPA ──cookie auth──▶ ASP.NET Core API ──X-Api-Key──▶ FastAPI AI service ──▶ Unsloth or Ollama (local)
                                 │                                │
                             PostgreSQL                      (Claude: later)
```

- **The .NET side is a modular monolith.** It ships as one deployable, but each module is a self-contained Clean Architecture slice with its own DbContext and its own Postgres schema. Any module can be extracted into a microservice later without being rewritten (see ADR-0001).
- **The browser never calls the AI service directly.** .NET owns auth, data, and the active-model setting. On every AI call it sends the patient context, the chosen `provider`/`model`, and the user's `language`, so a model switch takes effect on the next request.
- **The AI service is stateless.** It has no database. It holds a provider interface (`LLMProvider`) with two implementations: `UnslothProvider` (the `llama-server` that ships with Unsloth, through its OpenAI-compatible API) and `OllamaProvider`.
- The Vite dev server proxies `/api` to .NET, so the app is same-origin and the auth cookie needs no CORS setup.

### Modules

| Module id | Responsibility | DB schema | Depends on (via Contracts only) |
|---|---|---|---|
| `identity` | Login, roles (Admin, Doctor), users, language preference | `identity` | — |
| `patients` | Patient records | `patients` | — |
| `clinical` | Appointments, visit notes, signing | `clinical` | patients |
| `copilot` | AI settings, AI client, audit log, summary and SOAP use cases | `copilot` | identity, patients, clinical |
| `ai-service` | Python: providers, prompts, generation | — | — |

Build order: shared kernel + identity, with ai-service in parallel → patients → clinical → copilot.

### Module rules (enforced by architecture tests)

1. **Clean Architecture inside each module.** `Domain` ← `Application` ← `Infrastructure` and `Presentation`. Domain references nothing outside the Shared Kernel.
2. **Modules talk only through `*.Contracts`.** These are public interfaces and DTOs (e.g. `IPatientsModule.GetClinicalContextAsync`). No module may reference another module's Domain, Application, Infrastructure, or DbContext.
3. **No cross-schema foreign keys or joins.** Other modules' data is referenced by ID only.
4. **CQRS in code.** Commands go through domain entities and EF Core change tracking and return IDs or nothing. Queries are separate handlers that read lean projections with `AsNoTracking()` straight into response DTOs. There is one database per module, with no separate read store.
5. **The CQRS plumbing is hand-rolled.** `ICommandHandler<TCommand>`, `ICommandHandler<TCommand,TResult>`, and `IQueryHandler<TQuery,TResult>` live in the Shared Kernel, with a validation decorator (FluentValidation). Handlers are injected straight into controller actions. There is no mediator library (MediatR is now commercially licensed, and a dispatcher isn't needed).

## Tech Stack

| Layer | Choice |
|---|---|
| Backend | .NET 10 (LTS) modular monolith, ASP.NET Core controllers (`[ApiController]`), EF Core 10 + Npgsql (DbContext per module), ASP.NET Core Identity (cookie auth), FluentValidation, Scrutor (handler registration and decorators) |
| AI service | Python 3.13, FastAPI, Pydantic v2, httpx, managed with `uv` |
| LLM | Local, through Unsloth's `llama-server` (default, model `unsloth/Qwen3.5-4B-GGUF`) or Ollama. Claude provider deferred. |
| Frontend | React 19 + TypeScript, Vite, React Router, TanStack Query, Tailwind CSS (logical properties for RTL) + shadcn/ui, react-i18next (English + Arabic, RTL) |
| Database | PostgreSQL 17 (Docker) |
| Job queue and caches | Redis 8 (Docker), StackExchange.Redis |
| Production (steps 2 to 6) | Redis (job queue, cache, rate-limit counters), shared Data Protection keys on a volume, Nginx (load balancer), OpenTelemetry (traces and metrics), k6 (load tests) |
| Tests | xUnit + WebApplicationFactory + Testcontainers, NetArchTest (architecture rules); pytest + respx; Vitest + Testing Library; Playwright (E2E) |

## Data Model

| Module · Entity | Key fields |
|---|---|
| identity · `User` | Email, FullName, Role (`Admin` \| `Doctor`), PreferredLanguage (`en` \| `ar`), IsActive |
| patients · `Patient` | Id, Mrn (unique, generated), FirstName, LastName, DateOfBirth, Sex, Phone, Allergies, ChronicConditions, CreatedAt, Version (`xmin`) |
| clinical · `Appointment` | Id, PatientId, DoctorId, ScheduledAt, Reason, Status (`Scheduled` \| `Completed` \| `Cancelled`) |
| clinical · `VisitNote` | Id, PatientId, DoctorId, AppointmentId?, RawNotes, Subjective, Objective, Assessment, Plan, Status (`Draft` \| `Signed`), AiDrafted (bool), AiModel?, CreatedAt, SignedAt?, Version (`xmin`) |
| copilot · `AiSettings` | Single row: Provider, Model, UpdatedById, UpdatedAt |
| copilot · `AiAuditLog` | Id, UserId, PatientId, Operation (`Summary` \| `SoapDraft`), Provider, Model, LatencyMs, Success, ErrorCode?, CreatedAt. **No prompt or response content is stored.** |

`PatientId`, `DoctorId`, and `UserId` outside their owning module are plain IDs, not foreign keys.

## API Contracts

### Public API (.NET, consumed by React). All routes except login require auth.

| Method & route | Role | Purpose |
|---|---|---|
| `POST /api/auth/login`, `POST /api/auth/logout`, `GET /api/auth/me`, `PUT /api/auth/me/language` | any | Session and language preference |
| `GET /api/patients?search=&page=` · `GET /api/patients/{id}` · `POST /api/patients` · `PUT /api/patients/{id}` (needs the `version` from GET; 409 `patients.stale` when the patient changed since) | Doctor | Patients |
| `GET /api/appointments?date=&doctorId=` · `POST /api/appointments` · `PATCH /api/appointments/{id}/status` | Doctor | Appointments |
| `GET /api/patients/{id}/visits` · `GET /api/visits/{id}` · `POST /api/visits` · `PUT /api/visits/{id}` · `POST /api/visits/{id}/sign` | Doctor | Visit notes. Signed notes return `409` on edit. `PUT` and `sign` carry the `version` the doctor last read; a stale one returns `409`. |
| `POST /api/patients/{id}/ai/summary` | Doctor | Queues a history summary: `202 { jobId }`. The job's result is `{ summary, visitsUsed, model }`. With no signed visits, `summary` is `null`, `visitsUsed` is 0, and no AI call is made; the UI shows the translated "No prior visits". A stored summary comes back as a job that is already completed; `?refresh=true` asks the model again. |
| `POST /api/visits/{id}/ai/soap-draft` | Doctor | Queues a draft from RawNotes: `202 { jobId }`. The job's result is the S/O/A/P fields. **The draft is returned, not saved.** |
| `GET /api/ai/jobs/{id}` | Doctor (own jobs) | `{ id, operation, status, position, result, errorCode }`. Status is `Queued`, `Running`, `Completed` or `Failed`. Unknown, expired or another doctor's job: 404. |
| `GET /api/ai/jobs/{id}/events` | Doctor (own jobs) | The same object as server-sent events, on every change and at least every 15 seconds. The stream ends when the job finishes. |
| `GET /api/admin/ai/providers` · `GET /api/admin/ai/settings` · `PUT /api/admin/ai/settings` | Admin | Model selection. PUT rejects models not in the provider list. |
| `GET /api/admin/users` · `POST /api/admin/users` · `PATCH /api/admin/users/{id}` | Admin | Users |

Errors use RFC 9457 `ProblemDetails`. When AI fails, the API returns `503` with `code: "ai_unavailable"` and the rest of the app keeps working.

### Internal AI service (FastAPI). Every request requires the `X-Api-Key` header.

```
GET  /health                    → { "status": "ok" }
GET  /v1/providers              → [{ "provider": "unsloth", "available": true, "models": ["unsloth/Qwen3.5-4B-GGUF"] }, { "provider": "ollama", ... }]

POST /v1/summaries/patient-history
  req: { provider, model, language,                     // "en" | "ar": output language
         patient: { ageYears, sex, allergies, chronicConditions },
         visits: [{ date, assessment, plan }] }        // max 20 most recent signed visits
  res: { summary: string, visitsUsed: int, provider, model, latencyMs }   // visitsUsed: how many fit the prompt budget, newest first

POST /v1/notes/soap-draft
  req: { provider, model, language,
         patient: { ageYears, sex, allergies, chronicConditions },
         rawNotes: string }                             // max 8,000 chars
  res: { subjective, objective, assessment, plan, provider, model, latencyMs }
```

- .NET sends **no direct identifiers** (no name, MRN, phone, or exact date of birth). It sends age and clinical fields only.
- SOAP output is constrained by a JSON schema (`response_format` for Unsloth, `format` for Ollama) and is validated with Pydantic. On invalid output it retries once, then returns `502 {code: "invalid_model_output"}`.
- An unknown provider or model returns `400`. If the provider is unreachable, it returns `503`. The .NET-side timeout is 640s, above the AI service's 620s request timeout and 600s provider timeout. Calls run as background jobs, so no browser request waits for them.

## Commands

```bash
# Infrastructure
docker compose up -d                          # PostgreSQL on :5432, Redis on :6379
llama-server -hf unsloth/Qwen3.5-4B-GGUF:Q4_K_M --alias unsloth/Qwen3.5-4B-GGUF --no-mmproj --port 8081 -c 8192 -np 1

# Backend (backend/)
dotnet build HospitalAI.slnx
dotnet test HospitalAI.slnx
dotnet run --project src/Bootstrapper/HospitalAI.Host   # :5080, applies all module migrations + seeds synthetic data in Development
dotnet ef migrations add <Name> \
  --project src/Modules/<Module>/HospitalAI.Modules.<Module>.Infrastructure \
  --startup-project src/Bootstrapper/HospitalAI.Host

# AI service (ai-service/)
uv sync
uv run fastapi dev app/main.py --port 8000
uv run pytest
uv run ruff check . && uv run ruff format --check .

# Frontend (frontend/)
npm install
npm run dev                                   # :5173, proxies /api → :5080
npm run test
npm run lint
npm run build
E2E_DOCTOR_PASSWORD=<password> E2E_ADMIN_PASSWORD=<password> npm run e2e    # browser tests, against the Docker setup on :8088
```

## Project Structure

```
HospitalAI/
├── SPEC.md
├── docker-compose.yml
├── docs/                       → intent, ADRs
├── backend/
│   ├── HospitalAI.slnx
│   ├── Directory.Build.props   → shared settings (net10.0, nullable, TreatWarningsAsErrors)
│   ├── Directory.Packages.props → central package versions
│   ├── src/
│   │   ├── Bootstrapper/HospitalAI.Host/      → Program.cs: composes modules, auth, ProblemDetails, seeding
│   │   ├── Shared/
│   │   │   ├── HospitalAI.Shared.Kernel/          → Entity, Result/Error, CQRS interfaces, IClock
│   │   │   └── HospitalAI.Shared.Infrastructure/  → validation decorator, EF conventions, module registration
│   │   └── Modules/
│   │       └── <Module>/                     → Identity, Patients, Clinical, Copilot; each has:
│   │           ├── HospitalAI.Modules.<Module>.Domain/          → entities, value objects, domain rules
│   │           ├── HospitalAI.Modules.<Module>.Application/     → Commands/, Queries/, validators, ports
│   │           ├── HospitalAI.Modules.<Module>.Infrastructure/  → DbContext, configs, migrations, adapters
│   │           ├── HospitalAI.Modules.<Module>.Presentation/    → API controllers
│   │           └── HospitalAI.Modules.<Module>.Contracts/       → public interface + DTOs for other modules
│   └── tests/
│       ├── HospitalAI.ArchitectureTests/      → layer and module-boundary rules
│       └── HospitalAI.Modules.<Module>.Tests/ → unit + integration per module
├── ai-service/
│   ├── pyproject.toml
│   ├── app/
│   │   ├── main.py
│   │   ├── routers/            → providers, summaries, notes
│   │   ├── providers/          → base.py (LLMProvider protocol), unsloth.py, ollama.py, registry.py
│   │   ├── prompts/            → versioned prompt templates
│   │   └── schemas.py
│   └── tests/
└── frontend/
    ├── src/
    │   ├── features/           → auth, patients, appointments, visits, copilot, admin
    │   ├── components/ui/      → shadcn components
    │   └── lib/                → api client, query setup
    └── e2e/
```

The Copilot module's `IAiClient` port (in Application) is implemented in Infrastructure by an `HttpClient` that calls the Python AI service.

## Code Style

**C#:** one file per command or query (handler, record, and validator together), records for DTOs, `Result<T>` for expected failures instead of exceptions, domain rules inside entities, async throughout, nullable enabled, `TreatWarningsAsErrors`.

```csharp
// Domain — the rule lives on the entity
public sealed class VisitNote : Entity
{
    public Result Sign(DateTimeOffset now)
    {
        if (Status == VisitStatus.Signed) return VisitErrors.AlreadySigned(Id);
        Status = VisitStatus.Signed;
        SignedAt = now;
        return Result.Success();
    }
}

// Application — command side (write model, tracked)
public sealed record SignVisitCommand(Guid VisitId) : ICommand;

internal sealed class SignVisitHandler(ClinicalDbContext db, TimeProvider clock)
    : ICommandHandler<SignVisitCommand>
{
    public async Task<Result> Handle(SignVisitCommand cmd, CancellationToken ct)
    {
        var note = await db.VisitNotes.FindAsync([cmd.VisitId], ct);
        if (note is null) return VisitErrors.NotFound(cmd.VisitId);

        var result = note.Sign(clock.GetUtcNow());
        if (result.IsSuccess) await db.SaveChangesAsync(ct);
        return result;
    }
}

// Application — query side (read model, untracked projection)
internal sealed class GetPatientVisitsHandler(ClinicalDbContext db)
    : IQueryHandler<GetPatientVisitsQuery, IReadOnlyList<VisitSummaryDto>>
{
    public async Task<Result<IReadOnlyList<VisitSummaryDto>>> Handle(GetPatientVisitsQuery q, CancellationToken ct) =>
        await db.VisitNotes.AsNoTracking()
            .Where(v => v.PatientId == q.PatientId)
            .OrderByDescending(v => v.CreatedAt)
            .Select(v => new VisitSummaryDto(v.Id, v.CreatedAt, v.Status, v.Assessment))
            .ToListAsync(ct);
}

// Presentation — thin controller action, maps Result → HTTP
[ApiController]
[Route("api/visits")]
public sealed class VisitsController : ControllerBase
{
    [HttpPost("{id:guid}/sign")]
    public async Task<IResult> Sign(Guid id, [FromServices] ICommandHandler<SignVisitCommand> handler, CancellationToken ct) =>
        (await handler.Handle(new SignVisitCommand(id), ct)).ToHttpResult();
}
```

**Python:** type hints everywhere, Pydantic models at every boundary, providers implement one protocol, ruff for lint and format.

```python
class LLMProvider(Protocol):
    name: str
    async def list_models(self) -> list[str]: ...
    async def generate_json(self, model: str, system: str, user: str, schema: type[T]) -> T: ...
    async def generate_text(self, model: str, system: str, user: str) -> str: ...
```

**TypeScript:** strict mode, feature folders, server state only through TanStack Query, no `any`.

**Naming:** PascalCase in C#, snake_case in Python, camelCase in JSON on every wire.

## Testing Strategy

| Level | Backend (.NET) | AI service (Python) | Frontend |
|---|---|---|---|
| Architecture | NetArchTest: layer direction inside each module; modules reference only other modules' `Contracts`; Domain has no EF Core or ASP.NET references; command handlers don't use `AsNoTracking`, query handlers don't call `SaveChanges` | — | — |
| Unit | Domain rules (signing, status transitions) | Prompt building, schema validation, retry-on-invalid | Components with logic (SOAP editor, model picker) |
| Integration | Controllers via WebApplicationFactory + Testcontainers Postgres, with a **fake AI client** | Routers via FastAPI TestClient, model servers mocked with respx | — |
| E2E | — | — | Playwright: the full demo flow, creating and editing a patient, and switching the AI model (success criteria 1–4) |

- AI tests never depend on real model output. The real model is checked by one manual smoke test per prompt change.
- Every endpoint has tests for authorization (wrong role → 403) and validation.
- No coverage threshold in V1. Every acceptance criterion below needs at least one automated test.

## Boundaries

- **Always:** run that module's tests before committing; validate all inputs at the API boundary; keep AI output labeled as an "AI draft" in the UI until the doctor signs; use only synthetic seed data; keep secrets in user-secrets or `.env` (git-ignored).
- **Ask first:** adding dependencies beyond this spec; changing the database schema after the initial migration; changing the .NET ↔ AI contract or any module's `Contracts`; adding a new LLM provider; adding a module; extracting a module into its own service.
- **Never:** reference another module's internals or query its schema; commit secrets or real patient data; send direct patient identifiers to the AI service; let AI output be saved or signed without explicit doctor action; log prompt or response content; let the browser call the AI service directly; delete or skip failing tests to get to green.

## Success Criteria

1. **Summary:** a doctor opening a seeded patient with at least 3 signed visits gets a summary that mentions their allergies and chronic conditions. A patient with no visits gets "No prior visits" without an LLM call.
2. **SOAP draft:** for typed rough notes, the four S/O/A/P fields are filled in the editor, marked "AI draft", editable, and **not saved** until the doctor saves.
3. **Signing:** a signed note is read-only in the UI, and `PUT` on it returns `409`.
4. **Model switch:** the admin dropdown lists only models that Unsloth or Ollama currently offers. After the admin selects a different model, the next AI call's audit log row records the new model, with no restart.
5. **Authorization:** a Doctor gets `403` on `/api/admin/*`. An unauthenticated request gets `401` on every route except login. A request to the AI service without `X-Api-Key` gets `401`.
6. **Resilience:** with the model server stopped, AI buttons show "AI unavailable" and patients, appointments, and notes all keep working.
7. **Privacy:** no request to the AI service contains name, MRN, phone, or date of birth (enforced by an integration test on the fake AI client).
8. **Audit:** every AI call, successful or not, writes one `AiAuditLog` row.
9. **Bilingual:** switching to Arabic flips the whole layout to RTL with no untranslated strings (a test fails on a missing translation key), and AI summaries and drafts come back in Arabic.
10. **Module boundaries:** the architecture test suite passes, and fails if any module references another module's non-Contracts project.
11. **Setup:** following the README on a clean clone gets to a seeded, logged-in demo with `docker compose up` plus three run commands.

## Production Scope

Approved 2026-12-27; reasons are in ADR-0003. Each step ends with passing tests.

1. **AI flow:** visit notes with signing, SOAP drafts, history summaries, model switching, audit log. AI calls were synchronous in this step.
2. **Concurrency:** AI calls become background jobs on a Redis queue, with a cap on parallel jobs, idempotency keys, and live progress.
3. **Caching:** AI summaries (invalidated when a note is signed) and the per-request user lookup.
4. **Rate limiting:** per-user limits shared through Redis, stricter for AI and login.
5. **Load balancing:** Nginx in front of several API instances with shared Data Protection keys.
6. **Reliability and proof:** retries, circuit breaker, OpenTelemetry, CI, and k6 load tests with recorded results.
## Out of Scope (Deferred)

- Claude API provider: the interface is ready, but there's no API key yet.
- Voice consultation transcription: needs speech-to-text, audio storage, and consent.
- Symptom triage: liability and clinical-validation work.
- Operations forecasting (beds, no-shows, staffing): needs historical data.
- Chat over hospital data: needs a query-safety design.
- Billing, pharmacy, labs, beds, staff scheduling, and a receptionist role: these are the full HMS core.
- Multi-tenancy, HIPAA/GDPR certification, and real patient data.
- Microservice extraction, an outbox, and an API gateway: the module boundaries are designed for this, but none is needed while there's one deployable (see ADR-0001).
- For now: the appointments and user management screens.
- Separate read databases or projections: CQRS stays in code until a measured read-performance problem justifies them.

## Decisions

- Default model: `unsloth/Qwen3.5-4B-GGUF` through the `unsloth` provider, with thinking turned off. The migration changes only an untouched default and keeps a model that an admin chose. Results are in [the spike](docs/spikes/soap-qwen35-unsloth.md).
- Look of the app: design D, friendly blue. Colours, fonts and rules are in [the design spec](tasks/spec-design-d.md). Solid red is used only for allergies.
- UI languages: English and Arabic (RTL), switchable per user. AI output follows the user's UI language.
- Doctors book their own appointments in V1. There is no receptionist role.
- The .NET side is a modular monolith, with Clean Architecture per module (ADR-0001).
- CQRS is done in code: separate command and query handlers over one database per module (ADR-0002).
- Patients are visible to every Doctor; Admin gets 403 on all patient routes. No patient-to-doctor assignment, no delete or deactivate, no duplicate detection beyond the MRN.
- Appointments: any Doctor can list any doctor's day (read-only). A Doctor books only for themselves. Only the owning doctor changes an appointment's status or edits and signs its visit notes; anyone else gets 403.
- MRN: sequential from a Postgres sequence, formatted `MRN-000001`, unique index.
- Patient validation: FirstName and LastName required (1 to 100 characters); DateOfBirth required, not in the future, at most 120 years ago; Sex is `Male` or `Female`; Phone optional (7 to 20 characters of digits, `+`, spaces and dashes); Allergies and ChronicConditions are lists of up to 20 strings of up to 100 characters each, and an empty list means none recorded.
- Patient search: case-insensitive contains on first name, last name, full name and MRN; no Arabic normalization; page size 20, ordered by last name then first name; the response carries the total count; `page` below 1 returns 400.
- Time: `ScheduledAt` is stored as UTC; the browser converts to local time; `GET /api/appointments?date=` takes a local calendar date plus the browser's UTC offset.
- Booking: no duration and no overlap check; a date before today returns 400; `Reason` is optional, up to 500 characters.
- Appointment status: `Completed` and `Cancelled` are final; any further transition, including repeating the same status, returns 409. Completing does not require a visit note, and signing does not complete the appointment.
- Visit notes: at most one per appointment (a second returns 409); notes can also exist without an appointment. Signing requires all four SOAP fields non-empty, sets `SignedAt`, and is final (no unsign or addendum in V1). Drafts use an optimistic concurrency token (`xmin`); a stale save returns 409.
- No access auditing of patient records in V1; only the AI audit log exists.
- Copilot use cases are query handlers, because they return data and change no clinical state. They write only the audit row, through `IAiAuditWriter`.
- `Identity.Contracts` exposes `IIdentityModule.GetPreferredLanguageAsync`, so the copilot can ask for output in the user's language.
- A SOAP draft needs saved, non-blank raw notes on the caller's own unsigned visit: blank returns 400, someone else's visit 403, a signed visit 409.
- `AiDrafted` and `AiModel` are set when a save says the text came from an AI draft, and they stay set through later edits.
- Raw notes and SOAP text are free text. The API never adds identifiers to an AI request, but it doesn't redact a name that a doctor types into a note.
- The context window is 8,192 tokens (`OLLAMA_NUM_CTX` for Ollama, `-c 8192` on the Unsloth server), because the default can silently cut long notes and histories.
- AI jobs live in Redis. A waiting job holds only ids and is checked again when it runs. A result holds clinical text and expires 15 minutes after the job ends; an unfinished job expires after an hour. Redis doesn't write to disk, so a Redis restart loses the jobs and the doctor starts again.
- `AiJobs:MaxParallel` (default 1, matching the model server's one slot) is the limit across all API instances, not per instance.
- A worker holds a job for 60 seconds at a time and keeps renewing. If it dies, the job goes back to the front of the queue; after two lost workers it fails. A worker that shuts down normally puts its job back without using an attempt.
- `Idempotency-Key` (optional, up to 100 characters) is scoped to the user: repeating a request with the same key returns the same job, and using the key for something else returns 409 `ai_jobs.key_reused`.
- Every failure of the AI itself appears as `errorCode: ai_unavailable` on the job. With Redis down, the AI endpoints return 503 `ai_unavailable` and everything else keeps working.
- Closing the page doesn't stop a job.
- Summaries are cached in Redis for up to 24 hours, one per patient and language, and shared between doctors. Each is stored with a hash of the exact request sent to the model, so signing a visit or changing the patient's data or the model makes it unusable without a separate clearing step. The old text stays in Redis until it is replaced or expires. A prompt change in the AI service is not part of the hash and takes up to 24 hours to show.
- A summary served from the cache writes no audit row, because no AI call is made.
- The user lookup on every request is cached for 60 seconds. Changes made through `IUserRepository` clear it at once on every instance, and nothing is cached for the next 5 seconds, so a slow reader can't put old data back. A user changed directly in the database, or while Redis is unreachable, can keep the old access for up to 60 seconds.
- With Redis down, both caches are skipped and the database is used.
- Request limits are counted in Redis, so all API instances share them: 300 requests a minute per user (per IP address when signed out), 10 AI requests a minute per user, 30 sign-ins a minute per IP address, and 10 sign-ins per 5 minutes for one account from one address. Unused allowance refills steadily. `/health` is not limited. The numbers can be changed under `RateLimits`.
- Successful sign-ins count too, and an unknown email is limited like a real one, so the limit doesn't reveal which accounts exist. The email is stored only as a hash. An attacker using many addresses is not stopped by the per-account limit, because a limit on the account alone would let anyone lock a doctor out.
- Going over a limit returns 429 `rate_limited` with `Retry-After`. A user can have 5 unfinished AI jobs (`AiJobs:MaxUnfinishedPerUser`); one more returns 429 `ai_jobs.too_many`.
- With Redis down, requests are not limited, so doctors can keep working. This includes sign-in attempts.
- The IP address is the direct connection's, unless that connection comes from `LoadBalancer:TrustedNetwork`. Then it is the one Nginx forwards. Nginx overwrites any `X-Forwarded-For` the client sends.
- Several identical API copies run behind Nginx (`API_COPIES`, default 3). Any copy can answer any request. Nginx finds copies through Docker's DNS, so adding or removing one needs no Nginx restart.
- When a copy fails, Nginx sends GET requests to another one. A POST that already reached a copy is not repeated and returns 502 or 504. The browser repeats only AI requests, with the same `Idempotency-Key`.
- Sign-in cookie keys are files on a volume that all copies share. They are not in Redis, because Redis keeps nothing on disk here. The files are not encrypted, so access to the volume must be restricted. Copies on several machines need shared storage.
- Outside Development, the API doesn't change the database when it starts. Running it once with `--PrepareOnly=true` applies migrations, creates the first accounts and the cookie keys, then exits. Compose does this before starting the copies.
- The Nginx access log leaves out query strings, because a patient search contains a name.
- The gateway serves plain HTTP and listens only on this computer by default. HTTPS must be added before anyone else uses it.
- On Docker Desktop, Nginx can see every outside client as one address, so they share the sign-in limit per address.
- An AI call that can't connect or gets 503 is tried up to 3 times, about 1 and 2 seconds apart. Timeouts and invalid output are not repeated, because each try can hold the model for minutes.
- When at least half of 5 or more recent tries in 2 minutes fail, the API copy stops calling the AI service for 30 seconds. Jobs it picks up in that time fail at once with `ai_unavailable` and are audited as `circuit_open`. Each copy decides for itself.
- Traces and metrics are sent only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set. Traces contain ids, routes and SQL text without values, but no query strings, names, clinical text or prompts. A new kind of trace data needs a check for this.
- The Grafana setup is for this computer only: it has no real sign-in and keeps no data after it is removed.
- Demo data is seeded only when `Seed:DemoData` is true and there are no patients yet.
