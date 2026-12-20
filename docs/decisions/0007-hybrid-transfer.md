# ADR 0007 — Inline JSON and managed artifact transfer

Accepted for Phase 2B on 2026-12-21.

## Context

Large intermediate datasets can overwhelm the memory budget of a sequential workflow.

## Decisions

Count compact UTF-8 collections. Pass larger content explicitly through a streamed artifact and a reserved two-field JSON envelope. Authorize reads from declared producer bindings. See [runtime data flow](../architecture/runtime-data-flow.md).

## Consequences

The three binding sources remain unchanged. Handlers choose transfer mode and must handle quota errors.
