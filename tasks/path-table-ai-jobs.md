# Path table: background AI jobs

| Path | Expected | Covered by |
|---|---|---|
| Draft or summary requested | 202 with a job id and a `Location` | `CopilotApiTests`, `AiJobApiTests` |
| Not allowed: no raw notes, signed visit, unknown visit or patient | 400, 409, 404 before anything is queued | `CopilotApiTests` |
| Several jobs waiting | first in, first out; each shows its place | `RedisAiJobStoreTests` |
| Several instances | `MaxParallel` holds across all of them | `RedisAiJobStoreTests` |
| Live progress | place, then running, then the result; the stream ends | `AiJobApiTests`, `visits.test.tsx` |
| Same idempotency key again, also 20 at once | same job, one model call | `AiJobApiTests`, `RedisAiJobStoreTests` |
| Same key for another request; key too long | 409; 400 | `AiJobApiTests` |
| Request lost on the network | the browser repeats it once with the same key | `visits.test.tsx` |
| Another doctor's job, unknown job | 404 | `AiJobApiTests` |
| Signed out, or admin | 401, 403 | `CopilotApiTests` |
| AI failure of any kind | job fails with `ai_unavailable`; audited with the real reason | `CopilotApiTests` |
| Visit signed while its draft waits | job fails with `visits.already_signed`; no model call | `AiJobApiTests` |
| Worker dies | job runs again first; the dead worker's late result is ignored | `RedisAiJobStoreTests` |
| Worker dies twice on one job | job fails | `RedisAiJobStoreTests` |
| Job longer than the lease | stays with its worker while renewed | `RedisAiJobStoreTests` |
| Instance shuts down mid-job | job goes back and another instance finishes it; the cut-off call is audited as cancelled | `AiJobShutdownTests` |
| Job or result expires | 404, skipped by workers | `RedisAiJobStoreTests` |
| Redis down | 503 `ai_unavailable` | `RedisAiJobStoreTests` (store level) |
| Live updates refused | the browser reads the job directly | `visits.test.tsx` |
| Page reloaded while a summary runs | a second job is queued, and it reuses the first one's summary | `SummaryCacheTests` |
| Worker killed mid-call | | not covered: that call leaves no audit row |

Live check, 2026-12-27: two API instances, Redis 8, PostgreSQL 17 and Qwen3.5 4B. Three jobs ran one at a time in order. One instance was killed 12 seconds into a job; the other took the job over when the 60-second lease ended and finished it. A summary of a patient with 10 long visits, which used to pass the 150-second limit, completed in 290 seconds.
