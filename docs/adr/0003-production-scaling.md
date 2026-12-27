# ADR-0003: Scale the monolith out, with Redis and Nginx

Status: accepted · Date: 2026-12-27

## Context
V1 was planned as a single-instance demo. The goal now includes running it like a production system. Two facts drive the design:
- One AI call took 33 to 105 seconds in the [SOAP spike](../spikes/soap-qwen.md), and a local model handles few calls at once. Holding an HTTP request open for each call doesn't scale.
- Cookie validation reads the user from the database on every authenticated request.

## Decision
Keep the modular monolith (ADR-0001) and run several identical instances of it.
- **Redis** holds what instances share while running: the AI job queue, caches and rate-limit counters.
- **A shared volume** holds the Data Protection keys (without shared keys, a cookie issued by one instance is rejected by the others). Changed in step 5: the first plan was Redis, but Redis writes nothing to disk here, so a restart would lose the keys and later instances would create different ones.
- **Nginx** balances load across the instances. No sticky sessions are needed, because instances keep no session state.
- **AI calls become background jobs** with a cap on parallel work. The browser gets a job id and follows its progress.
- **OpenTelemetry** provides traces and metrics, and **k6** measures the result.

The synchronous AI endpoints come first (step 1), so the feature works before it is made asynchronous.

## Alternatives
- **RabbitMQ or Kafka for jobs:** stronger delivery guarantees, but another service to run. Redis is needed anyway for the cache and rate limits.
- **Splitting the copilot into a microservice:** the slow part is already a separate service (Python), so this would add network failures without adding capacity.
- **In-memory cache and rate limits:** simpler, but each instance would count and cache separately.

## Consequences
- Redis becomes a runtime dependency, so each use needs a defined behaviour when Redis is down.
- Cached summaries hold clinical text, so they need an expiry and must be cleared when a note is signed.
- The model itself remains the throughput limit. The queue makes waiting orderly; it doesn't make the model faster.

## Revisit when
Jobs must survive a Redis failure, or a module needs to scale on its own.
