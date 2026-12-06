# Path table: T3, T5, T8

Scaffolding tasks. Cases that cannot happen on a path are marked n/a.

## T3: Identity module scaffold

| Path | Success | Failure | Duplicate | Empty | Limit | Abandoned | Switched option | Reopen to edit | Test |
|---|---|---|---|---|---|---|---|---|---|
| Host start applies `identity` migration | schema `identity` and `User` table exist | DB down: host fails to start with a clear error | second start: migration is a no-op | empty DB: schema created | n/a | n/a | n/a | n/a | integration (Testcontainers) |
| Seeder, Development only | `admin@hospital.local` (Admin) and `doctor@hospital.local` (Doctor) created, IsActive true | password missing from user-secrets: seeding fails with a clear error, no default password (added assumption) | second start: no duplicate users, passwords unchanged | n/a | n/a | n/a | non-Development environment: seeder does not run | n/a | integration |
| `User` entity | FullName, Role in (Admin, Doctor), PreferredLanguage in (en, ar), IsActive | invalid Role or language: rejected by the domain | duplicate email: rejected (added, not in task text) | empty FullName or email: rejected | FullName max length (added, not in task text) | n/a | n/a | n/a | unit |
| Module wiring via `IModule` | module registers its DbContext and services in the Host | n/a | module registered twice: not allowed | n/a | n/a | n/a | n/a | n/a | build + host start |
| Five-project layout (Domain, Application, Infrastructure, Presentation, Contracts) | all five build and reference each other in the allowed direction only | wrong reference: build or architecture test fails (T4) | n/a | n/a | n/a | n/a | n/a | n/a | build (architecture tests land in T4) |
| `User` defaults and seeded roles | new `User` has IsActive true; seeded admin has role Admin, seeded doctor has role Doctor | n/a | n/a | n/a | n/a | n/a | n/a | n/a | integration |

## T5: AI service skeleton

| Path | Success | Failure | Duplicate | Empty | Limit | Abandoned | Switched option | Reopen to edit | Test |
|---|---|---|---|---|---|---|---|---|---|
| `GET /health` | 200, no key needed | n/a | n/a | n/a | n/a | n/a | n/a | n/a | pytest |
| `/v1/*` with correct `X-Api-Key` | request passes the dependency | wrong key: 401 | n/a | missing header: 401 | n/a | n/a | n/a | n/a | pytest |
| Config load | values read from env | API key not set: service refuses to start (added requirement, flagged for approval) | n/a | empty API key: refuses to start | n/a | n/a | n/a | n/a | pytest |
| Config defaults | Ollama URL and timeouts have defaults when unset | invalid timeout (zero, negative, not a number): service refuses to start | n/a | n/a | n/a | n/a | n/a | n/a | pytest |
| Key dependency applied to every `/v1/*` route | each registered `/v1/*` route returns 401 without the key | n/a | n/a | n/a | n/a | n/a | n/a | n/a | pytest (iterates the app's routes) |
| Tooling | `uv run ruff check .` and `uv run pytest` pass | n/a | n/a | n/a | n/a | n/a | n/a | n/a | command |

## T8: Frontend skeleton

| Path | Success | Failure | Duplicate | Empty | Limit | Abandoned | Switched option | Reopen to edit | Test |
|---|---|---|---|---|---|---|---|---|---|
| `api` client, 2xx | typed JSON returned | n/a | n/a | 204: no body, no parse error | n/a | n/a | n/a | n/a | vitest |
| `api` client, 401 | triggers the unauthenticated handler | n/a | n/a | n/a | n/a | n/a | n/a | n/a | vitest |
| `api` client, ProblemDetails (4xx/5xx) | n/a | error carries title, detail, status | n/a | non-JSON error body: generic error | n/a | n/a | n/a | n/a | vitest |
| `api` client, 403 and network error | 403: error carries status 403; network failure: error with a generic message, no crash | n/a | n/a | n/a | n/a | n/a | n/a | n/a | vitest |
| Stack present | React Router, TanStack Query, Tailwind and shadcn wired; TS strict on | n/a | n/a | n/a | n/a | n/a | n/a | n/a | `npm run lint && npm run build` |
| Logical CSS properties only | no physical `left/right/ml/mr/pl/pr` utilities in `src` | test or lint fails naming the file | n/a | n/a | n/a | n/a | n/a | n/a | vitest scan |
| i18n language switch | `en` to `ar` sets `dir="rtl"` and `lang="ar"` on `<html>`; back sets `ltr` and `en` | unknown language: falls back to `en` | n/a | n/a | n/a | n/a | switch back and forth keeps the right `dir` | reload: language restored from the stored value | vitest |
| Locale key parity | every `en.json` key exists in `ar.json` and the reverse | test fails naming the missing key | n/a | empty value: fails | n/a | n/a | n/a | n/a | vitest |
| Vite proxy `/api` to :5080 (manual, not in Verify) | request reaches the backend | backend down: api client gets an error, not a hang | n/a | n/a | n/a | n/a | n/a | n/a | manual |

## Client result

Not applicable. No figures or records the client already sees elsewhere.
