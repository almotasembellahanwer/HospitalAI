# Load test results

Measured on 2026-12-27 with k6 and [doctor.js](../load-tests/doctor.js): 50 users at once, no pauses between requests. Each user repeats four reads: own profile, patient search, one patient, and that patient's visits. The database held 200 patients.

Everything ran on one plugged-in laptop (Intel(R) Core(TM) i7-8665U CPU @ 1.90GHz, 8 logical processors, 16 GB), including k6, Nginx, PostgreSQL and Redis. Each API copy was limited to one CPU core.

| API copies | Requests per second (median of runs) | 95% of requests faster than | Failed | Every run, requests per second |
|---|---|---|---|---|
| 1 | 649 | 165 ms | 0 | 306, 701, 649, 677, 597 |
| 2 | 1,139 | 83 ms | 0 | 1,446, 1,139, 1,105 |
| 3 | 1,385 | 70 ms | 0 | 1,427, 1,274, 1,342, 1,524 |

Three copies handled about twice the traffic of one, in less than half the time per request. The third copy adds little here because the laptop itself is nearly full: it was 83% busy during a three-copy run. The first one-copy run (306) is unexplained and is kept in the table.

## How it was measured
- All three copies were warmed up first, because a new .NET process needs minutes of traffic to reach full speed. Copies were then taken out of and put back into the network, so they stayed warm.
- Each run measured 20 seconds after 5 seconds of traffic, and the order of the runs was mixed.
- Request limits were raised for the test. All traffic used one doctor account.
- Earlier runs were thrown out: the laptop was on battery and went to sleep during two of them.

## Failures under load
| Event | Result |
|---|---|
| Copies killed or stopped nine times, 10 requests per second | 450 of 450 reads succeeded, slowest 1.23 s |
| All copies frozen for 66 seconds | errors stopped 1.3 seconds after they came back |

The first version of the Nginx settings skipped a copy for 5 seconds after one failure. When every copy stalled together, it skipped all of them and returned errors for about 10 seconds after they were back. It now takes 3 failures and skips for 2 seconds.

## AI calls
The model is the limit here, not the API: a summary of 3 visits took 82 to 112 seconds with Qwen3.5 4B on this laptop, and one runs at a time. More API copies don't change that. Not measured: many doctors asking for AI results at once, and a stored summary's response time.
