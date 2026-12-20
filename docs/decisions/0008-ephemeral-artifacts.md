# ADR 0008 — Ephemeral filesystem artifacts and staged publication

Accepted for Phase 2B on 2026-12-21.

## Context

A task may fail after writing multiple files. Another workflow may be writing concurrently.

## Decisions

Acquire exclusive root ownership. Reserve capacity incrementally, stage locally and compensate partial commits. Retain completed files by age and count until Step 2.8 owns expiry. See [runtime data flow](../architecture/runtime-data-flow.md).

## Consequences

Visibility follows coordinator success. Failed deletions remain charged. Restart cleans abandoned files and cannot resume a run.
