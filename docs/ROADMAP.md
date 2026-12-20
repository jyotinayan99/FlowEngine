# Development roadmap

See [status](STATUS.md) for completion, verification and the next action. The objectives below guide development without assigning every item to a release.

## Original objectives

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

## Milestones and scope

- Phase 1 (v0.1.0) covers objectives 1–4.
- Phase 2A (Steps 2.1–2.4) establishes sequential execution, state management and the initial failure and cancellation behavior from objectives 5 and 7–9.
- Phase 2B targets v0.2.0. [Step 2.5](specifications/phase-02/step-02-05-runtime-data-flow.md) connects tasks through inline data and temporary artifacts. Steps 2.6–2.7 refine failure and cancellation. Steps 2.8–2.10 cover execution history, execution HTTP routes and production handlers. Steps 2.11–2.12 cover end-to-end verification and release.

Parallel dispatch, automatic retries, timeouts, durable recovery, scheduling, distributed workers and production ETL connectors require separate design and acceptance criteria. No release date is assigned.
