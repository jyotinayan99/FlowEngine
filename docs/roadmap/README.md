# Development roadmap

v0.1.0 delivered items 1 through 4. [Phase 2A](../design/phase-02-execution-engine.md) implements sequential execution and in-memory state plus failure handling and cooperative cancellation from items 5 and 7 through 9. Phase 2B [Step 2.5](../design/runtime-data-flow.md) adds typed submission, named output binding, inline budgets and temporary artifacts. Phase 2 and v0.2.0 remain open.

## Original sequence

The Phase 1 plan (local ../../AGENTS/phase-01-specification.md) covers items 1–4. See the implementation history (local ../implementation/phase-01-progress.md) for completed work and previous attempts. Later items require separate design and acceptance criteria.

1. Workflow domain modeling.
2. JSON workflow definition and validation.
3. DAG construction and cycle detection.
4. Dependency resolution and topological ordering.
5. Sequential task execution.
6. Parallel task execution.
7. Workflow and task execution state management.
8. Failure handling and retries.
9. Cancellation and timeout management.
10. Persistence and execution recovery.
11. Workflow scheduling.
12. Distributed execution and workers.
13. ETL connectors and task plugins.
14. Monitoring and observability.
15. Security and access control.

The order is directional rather than a commitment to a specific release plan. In particular, persistence, distributed workers, and external services should follow validated execution semantics rather than be introduced speculatively.

## Phase 2A hardening

Worker recovery, cancellation ordering, scope cleanup and plan consistency checks are implemented locally. Next is Step 2.6 failure handling refinement. Broader cancellation policy, execution history, execution HTTP routes and built-in handlers follow in Steps 2.7 through 2.10. Parallel dispatch, persistence, retries and timeouts are deferred.
