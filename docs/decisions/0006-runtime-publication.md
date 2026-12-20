# ADR 0006 — Execution-scoped data and immutable publication

Accepted for Phase 2B on 2026-12-21.

## Context

Ready tasks need resolved values and callers can retain snapshots after completion.

## Decisions

Resolve parameters once at submission. Project successful task snapshots for named output lookup. The coordinator publishes a complete collection after scope cleanup. See [runtime data flow](../architecture/runtime-data-flow.md).

## Consequences

Consumers receive isolated JSON. Missing bindings fail before an attempt. Retaining a handle keeps successful outputs alive.
