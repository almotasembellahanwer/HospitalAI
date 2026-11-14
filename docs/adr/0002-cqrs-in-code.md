# ADR-0002: CQRS in code, single database per module

Status: accepted · Date: 2026-11-14

## Context
We want reads and writes separated. Writes need domain rules (signing locks a note, status transitions). Reads need fast, shaped data for screens. Separate read databases would add sync code, eventual consistency, and rebuild tooling.

## Decision
- **Commands:** load aggregates with EF Core change tracking, apply domain methods, then `SaveChanges`. They return `Result` or `Result<Id>`.
- **Queries:** separate handlers that project with `AsNoTracking()` straight into DTOs. They never load aggregates and never write.
- Plumbing is hand-rolled (`ICommandHandler`, `IQueryHandler`) with a FluentValidation decorator, registered with Scrutor. There's no mediator library.
- There's one database schema per module. Reads and writes hit the same tables.
- Architecture tests check that query handlers don't call `SaveChanges` and command handlers don't use `AsNoTracking`.

## Consequences
- We get clear read/write separation with no consistency lag.
- Moving to a separate read store later only touches query handlers.
- Read performance is bounded by the write schema. That's fine at V1 scale.

## Revisit when
A measured read path can't meet its latency target with indexes and projections.
