# Path table: reliability and proof

"Live run" is a manual check on 2026-12-27 with Nginx, three API copies, Grafana and Qwen3.5 4B.

| Path | Expected | Covered by |
|---|---|---|
| AI service unreachable or 503, then back | tried up to 3 times; the doctor sees only the result; one audit row | `AiReliabilityTests` |
| AI timeout or invalid model output | not repeated | `AiReliabilityTests` |
| Repeated failures | calls blocked, job fails at once, audited as `circuit_open` | `AiReliabilityTests`, live run |
| Break over and service back | calls work again | `AiReliabilityTests`, live run |
| Request, queue and worker | one trace, even though the job runs in the background | `AiReliabilityTests`, live run |
| Private details in traces | no patient, clinical, sign-in or search text | `TelemetryTests`, live run |
| Monitoring address not set | nothing is collected or sent | every other API suite runs without it |
| AI job metrics | reach Grafana's database | live run |
| Monitoring server down | requests still work | `TelemetryTests` uses an address where nothing listens |
| Load with 1, 2 and 3 copies | recorded | [load-tests.md](../docs/load-tests.md) |
| Tracing inside the Python AI service | | not covered: it shows as one step |
| Alerts | | not part of this setup |
