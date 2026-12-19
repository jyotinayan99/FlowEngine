# ADR 0005 — In-memory execution ownership and admission

Accepted for Phase 2A on 2026-12-19.

## Context

A plan describes dependencies. A handler can fail, be cancelled or release resources asynchronously. Requests may end before accepted work completes. The planning contract in [ADR 0004](0004-workflow-api.md) stays stateless.

## Decisions

- Keep immutable execution snapshots in Domain. Engine associates one validated definition with its plan. The pending queue owns each invocation until a single worker takes it. Only the coordinator advances active state.
- Register handlers explicitly by ordinal task type using keyed DI. Dispose an async scope for each invocation. Typed configuration is optional. Resolve prerequisites before creating the attempt.
- Extend [the effective graph](0003-effective-graph.md) with per-run counters and iterative terminal events. Select the least ready identifier after every completion. Stage barriers would delay eligible successors.
- Run a fixed number of async workers under the host. A bounded linked FIFO supports immediate removal of cancelled entries. A shared asynchronous signal wakes idle workers. A lock serializes admission, cancellation routing and final publication. Handler calls and awaits occur outside the lock.

## Consequences

A process restart loses work. Handlers must cooperate with cancellation. Queue removal by identifier costs a linear scan of pending work. Active tasks never overlap within a run. Independent workflows may overlap, so handler dependencies must respect scope boundaries. No execution endpoint or persistent history is introduced.
