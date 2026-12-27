# Path table: caching

| Path | Expected | Covered by |
|---|---|---|
| Same summary again | no model call; ready even while the queue is busy | `SummaryCacheTests` |
| Regenerate | model asked again; the new summary replaces the stored one | `SummaryCacheTests`, `visits.test.tsx` |
| Visit signed | stored summary not reused | `SummaryCacheTests` |
| Language or model changed | stored summary not reused; each language keeps its own | `SummaryCacheTests` |
| Allergies, conditions or age changed | stored summary not reused | not covered by its own test: part of the same hash; no edit endpoint exists yet |
| Two requests waiting for one patient | one model call | `SummaryCacheTests` |
| Summary failed | not stored | `SummaryCacheTests` |
| User read repeatedly | served from the cache for at most 60 seconds | `UserCacheTests` |
| User changed on one instance | every instance sees it on the next request | `UserCacheTests` |
| Slow reader finishes after a change | cannot put old data back | `UserCacheTests` |
| Redis down | summaries count as not stored; users come from the database | `SummaryCacheTests`; every other API suite runs without Redis |
| Speed gained | | not measured yet: k6 comes with P6 |
