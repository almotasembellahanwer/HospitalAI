# Path table: rate limiting

| Path | Expected | Covered by |
|---|---|---|
| AI requests over the limit | 429 `rate_limited` with `Retry-After`, counted across two API instances | `RateLimitingTests` |
| AI limit reached, other pages | still work | `RateLimitingTests` |
| One user over the general limit | other users not affected | `RateLimitingTests` |
| `/health` | never limited | `RateLimitingTests` |
| Repeated sign-ins for one account | stopped across two instances, even with the right password; letter case ignored | `RateLimitingTests` |
| Unknown email | limited like a real one | `RateLimitingTests` |
| Another account from the same address | can still sign in | `RateLimitingTests` |
| Many accounts from one address | stopped | `RateLimitingTests` |
| 50 requests at once with a limit of 10 | exactly 10 get through | `RateLimitingTests` |
| After the wait | requests work again | `RateLimitingTests` |
| Too many unfinished AI jobs, waiting or running | 429 `ai_jobs.too_many`; other users can still add jobs | `RedisAiJobStoreTests` |
| Summary already stored | not counted as an unfinished job | `RedisAiJobStoreTests` |
| Redis down | requests are not limited | the Host, Clinical, Identity and Patients suites run without Redis |
| Messages in the browser | English and Arabic | `auth.test.tsx`, `errorMessage.test.ts`, key parity test |
| Two different client addresses | counted separately | not covered: test clients have no address; add with Nginx in P5 |
| Bad `RateLimits` values | the API refuses to start | not covered |
