# ADR 0009 — Structured execution failures and failure isolation boundaries

Accepted for Phase 2B on 2026-12-21.

## Context

A handler, its scope and its staged files can fail independently. A shared worker ownership failure can affect other accepted executions. Error strings alone cannot establish ownership.

## Decisions

Extend ExecutionFailure with category, stage, recoverability and bounded flat diagnostics. Keep the first task failure and record direct unsuccessful prerequisites. Give orchestration invariants precedence within their workflow. Observe each worker independently and use one shutdown transition for fatal manager faults and explicit shutdown.

## Consequences

Independent tasks continue after ordinary failures. Operators can distinguish the original failure from cleanup errors without retaining exception trees. Recoverability does not schedule attempts. Shared storage remains owned until workers settle. See [execution architecture](../architecture/execution-engine.md).
