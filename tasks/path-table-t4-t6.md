# Path table: T4, T6

## T4: Auth endpoints and architecture tests

| Path | Success | Failure | Duplicate | Empty | Limit | Abandoned | Switched option | Reopen to edit | Test |
|---|---|---|---|---|---|---|---|---|---|
| `POST /api/auth/login` | 200, sets cookie (HttpOnly, SameSite=Strict), returns current user | wrong password: 401 ProblemDetails; unknown email: same 401 (no user enumeration); inactive user: 401 | login while already logged in: new cookie replaces the old, 200 | empty email or password: 400 validation | email over max length: 400 | n/a | login as Admin after Doctor on the same client: session is the Admin | n/a | integration |
| `POST /api/auth/logout` | 204, cookie cleared, next `/me` is 401 | not logged in: 401 | second logout: 401 | n/a | n/a | cookie expired before logout: 401 | n/a | n/a | integration |
| `GET /api/auth/me` | 200 with id, email, fullName, role, preferredLanguage | no cookie: 401 | n/a | n/a | n/a | expired or tampered cookie: 401 | n/a | user deactivated after login: 401 on the next request | integration |
| `PUT /api/auth/me/language` | 204, `me` returns the new language, persists after logout and login | invalid language (not en or ar): 400; not logged in: 401 | same language again: 204, no change | empty or missing body: 400 | n/a | n/a | en to ar and back persists each time | n/a | integration |
| `POST /api/auth/login`, inactive user | n/a | 401, no cookie set | n/a | n/a | n/a | n/a | n/a | n/a | integration |
| `POST /api/auth/login`, malformed email | n/a | 400 validation | n/a | n/a | n/a | n/a | n/a | n/a | integration |
| Error body shape | n/a | 400, 401 and 403 all return RFC 9457 ProblemDetails | n/a | n/a | n/a | n/a | n/a | n/a | integration |
| 401 versus 403 | n/a | unauthenticated: 401; authenticated with the wrong role: 403 | n/a | n/a | n/a | n/a | n/a | n/a | integration (probe routes) |
| Unauthenticated access to any other route | n/a | 401 on every route except login | n/a | n/a | n/a | n/a | n/a | n/a | integration (a probe route under the auth fallback policy) |
| Role policies (Admin, Doctor) | Admin reaches an Admin-only probe; Doctor reaches a Doctor probe | Doctor on an Admin-only probe: 403; Admin on a Doctor-only probe: 403 | n/a | n/a | n/a | n/a | n/a | n/a | integration |
| Cookie settings | HttpOnly and SameSite=Strict present; expiry set (value to confirm below) | n/a | n/a | n/a | n/a | n/a | n/a | n/a | integration |
| Architecture: layer direction | Domain, Application, Infrastructure and Presentation reference only inward | a wrong reference fails the test naming the type | n/a | n/a | n/a | n/a | n/a | n/a | architecture test |
| Architecture: Contracts-only cross-module refs | modules reference each other only through `*.Contracts` | direct reference to another module's inner layer fails | n/a | n/a | n/a | n/a | n/a | n/a | architecture test |
| Architecture: Domain free of EF and ASP.NET | Domain has no EF or ASP.NET reference | a reference fails the test | n/a | n/a | n/a | n/a | n/a | n/a | architecture test |
| Architecture: CQRS handler rules | commands return IDs or nothing; queries use `AsNoTracking` read projections | a violation fails the test | n/a | n/a | n/a | n/a | n/a | n/a | architecture test |

Decisions to confirm (not in the spec):
1. Cookie lifetime: 8 hours, sliding. No remember-me.
2. Failed-login lockout: none in V1; the same 401 is returned for every failure.
3. CSRF: SameSite=Strict only, no antiforgery token.
4. Password rules: minimum 8 characters on user creation (applies to T-admin user creation, not T4).

## T6: Provider abstraction, Ollama, `/v1/providers`

| Path | Success | Failure | Duplicate | Empty | Limit | Abandoned | Switched option | Reopen to edit | Test |
|---|---|---|---|---|---|---|---|---|---|
| `GET /v1/providers`, Ollama up | 200 `[{provider: "ollama", available: true, models: [...]}]`, models are the `name` strings from `/api/tags`; only `ollama` appears in V1 | missing or wrong key: 401 (regression of T5) | n/a | Ollama up with no models: `available: true`, `models: []` | many models: all listed | n/a | model installed or removed between calls: next call reflects it | n/a | pytest (respx) |
| `GET /v1/providers`, Ollama down | 200 with `available: false`, `models: []`, no 500 | n/a | n/a | n/a | n/a | n/a | Ollama comes back: next call is available | n/a | pytest (respx) |
| Ollama slow or timing out | n/a | respects the configured timeout, returns `available: false` | n/a | n/a | n/a | n/a | n/a | n/a | pytest (respx) |
| Ollama returns malformed JSON | n/a | `available: false`, no 500 | n/a | n/a | n/a | n/a | n/a | n/a | pytest (respx) |
| Ollama returns a non-200 status (404, 500) | n/a | `available: false`, no 500 | n/a | n/a | n/a | n/a | n/a | n/a | pytest (respx) |
| Live check | `curl` with the key shows `qwen2.5:7b` | n/a | n/a | n/a | n/a | n/a | n/a | n/a | manual, Ollama must be running |
| `OllamaProvider` conforms to the `LLMProvider` protocol | has `name`, `list_models`, `generate_json`, `generate_text` | n/a | n/a | n/a | n/a | n/a | n/a | n/a | pytest (protocol conformance only) |
| Registry lookup by provider name | `ollama` resolves to `OllamaProvider` | unknown name: a defined error the later endpoints map to 400 | n/a | empty name: same error | n/a | n/a | n/a | n/a | pytest |
| `OllamaProvider.generate_json` and `generate_text` | n/a, built and tested in T7 | n/a | n/a | n/a | n/a | n/a | n/a | n/a | not covered: behaviour tests are in T7; T6 covers only protocol conformance (row above) |
