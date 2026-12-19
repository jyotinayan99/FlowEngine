# FlowEngine

FlowEngine is a modular, API-first workflow orchestration engine built with .NET 10. It turns JSON workflow definitions into deterministic execution plans, showing which tasks can run in parallel and which must wait for data or other prerequisites.

[Run locally](docs/getting-started.md) · [Workflow reference](docs/workflows.md) · [Examples](examples/) · [Architecture](docs/architecture/overview.md)

## Current milestone — v0.1.0

**Active development.** FlowEngine currently validates workflows and plans their dependencies in memory. Each request is stateless. Task execution and persistence are planned for future milestones.

### How planning works

In the [retail ETL workflow](examples/retail-workflow.json), sales and inventory can be extracted independently. The merge task needs both datasets before it can start.

```mermaid
flowchart LR
    A[Extract sales] --> C[Merge]
    B[Extract inventory] --> C
    C --> D[Transform]
    D --> E[Load]
    E --> F[Notify]
```

FlowEngine infers dependencies from task inputs and combines them with explicit prerequisites. For example, the load task lists `transform` in `dependsOn` and consumes its output. The plan records one edge with both origins.

### Implemented capabilities

- Immutable, versioned workflow definitions with typed parameters and structured input bindings.
- Automatic dependency inference from task outputs.
- Deterministic ordering of directed acyclic graphs (DAGs) using Kahn’s algorithm.
- Cycle diagnostics that identify the tasks forming a loop.
- Root tasks, terminal tasks and dependency stages that reveal opportunities for parallelism.
- REST APIs for validation and planning with strict JSON contracts and structured errors.
- Configurable resource limits and cooperative cancellation.

### Upcoming capabilities

- Sequential and parallel task execution.
- An extensible registry for task handlers.
- Workflow and task execution state management.
- Persistent workflow definitions and execution history.
- Failure recovery, retries and scheduling.
- Distributed workers and ETL connectors.

## License

[Apache License 2.0](LICENSE)
