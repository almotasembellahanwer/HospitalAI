# Path table: load balancing

"Live run" is a manual check on 2026-12-27 with Nginx, three API copies and Qwen3.5 4B.

| Path | Expected | Covered by |
|---|---|---|
| Signed in on one copy, next request on another | accepted | `LoadBalancingTests`, live run |
| Copy with different keys | sign-in rejected | `LoadBalancingTests` |
| Empty production database | `--PrepareOnly=true` sets it up and exits; running it again is safe | `LoadBalancingTests`, live run |
| Clients behind Nginx | limited separately | `LoadBalancingTests`, live run |
| Client sends its own `X-Forwarded-For` | ignored | `LoadBalancingTests`, live run |
| Copies killed or stopped under traffic | GET requests still succeed | live run: 450 of 450 with nine stops |
| All copies down | GET tried twice, POST once, then 502 | live run |
| AI request lost with its copy | browser repeats it with the same key | `visits.test.tsx` |
| Copy stops while the browser follows an AI job | browser reconnects and gets the result | live run with a script that reconnects like a browser |
| Copy added | gets traffic without an Nginx restart | live run |
| Redis restarted | users stay signed in | live run |
| Patient search | name not in the Nginx access log | live run |
| Real browser through Nginx | | not covered |
| HTTPS, several machines | | not covered: not part of this setup |
| Throughput gained by more copies | | not measured yet: k6 comes with P6 |
