# ADR-0001: Modular monolith with Clean Architecture per module

Status: accepted · Date: 2026-11-14

## Context
We want HospitalAI to stay maintainable as it grows and to be able to split into microservices later. Today there is one developer and one V1 demo goal. Full microservices would add 4–5 deployables and databases, a message broker, a gateway, eventual consistency, and distributed tracing, which is roughly 2–3× the effort before the first AI feature works.

## Decision
The .NET backend is a **modular monolith**: one deployable, with the modules `identity`, `patients`, `clinical`, and `copilot`.
- Each module follows Clean Architecture (Domain, Application, Infrastructure, Presentation) and exposes a `Contracts` project as its only public surface.
- Each module owns its own DbContext and Postgres schema, with no cross-schema foreign keys or joins.
- Modules call each other in-process through `Contracts` interfaces.
- Architecture tests (NetArchTest) enforce these rules in CI.
- The Python AI service is a separate service from day one, because it uses a different runtime.

## Consequences
- One codebase to run, debug, and deploy, with in-process calls and no network failures between modules.
- Extracting a module later is mechanical: give it its own host, replace the in-process `Contracts` implementation with an HTTP or messaging client, and point it at its existing schema.
- Modules can't scale or deploy independently until they're extracted. That's acceptable for V1.
- Boundary discipline relies on the architecture tests. Without them, modules erode into a monolith.

## Revisit when
A module needs independent scaling or deployment cadence, or a second team owns part of the system.
