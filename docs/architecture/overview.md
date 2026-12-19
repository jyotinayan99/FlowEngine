# Architecture overview

FlowEngine is a .NET 10 modular monolith. One API process maps JSON into an immutable definition, validates its effective graph and returns a plan or validation summary. Each request stands alone.

| Project | Responsibility | Direct project references |
|---|---|---|
| Contracts | HTTP request and response DTOs | None |
| Domain | Definitions, binding variants, invariants and validation results | None |
| Application | Planner interface, limits and immutable graph results | Domain |
| Engine | Graph construction, ordering and cycle diagnostics | Application, Domain |
| Infrastructure | Reserved for future adapters | Application, Domain |
| Api | Controllers, mapping, configuration, logging and composition | Contracts, Application, Engine |

## Request lifecycle

1. The host checks request size and media type. The MVC input formatter rejects malformed JSON, unknown fields and duplicate keys. Strict parsing also applies inside arbitrary JSON objects, where handler-defined field names are allowed.
2. The mapper checks schema version and inexpensive limits before constructing domain objects. It distinguishes omitted fields from explicit nulls. Factories validate local constraints and copy JSON. Duplicate task IDs block graph construction.
3. The planner indexes all tasks, including isolated ones. Each explicit dependency and task output adds a prerequisite-to-consumer edge. Incoming maps combine origins. Missing references prevent traversal.
4. Kahn's algorithm picks the ordinal minimum ready ID. Each successor records its maximum predecessor depth plus one. Stages group IDs by depth for visualization. If tasks remain, iterative DFS reports a concrete back-edge path in the residual graph.
5. Both controller actions share these steps. The response mapper selects counts or the public graph. Request-local nodes stay inside Engine. The singleton planner and mapper hold no mutable request state.

Graph construction needs O(V + E) space plus the input. Priority queue traversal costs O(E + V log V). Sorting adjacency, bindings, stages and immutable result construction add costs. Repeated input references still require inspection even when they collapse to one edge.

## Operational boundaries

Positive limits are checked at startup. Defaults are provisional. The application checks Content-Length when present and buffers each workflow request up to the configured maximum. Newtonsoft.Json maps the validated JSON into contract DTOs. Domain objects clone mutable JSON tokens on input and access. Configure hosting and proxy limits separately. A server or proxy may reject requests before the application can produce its custom Problem Details. Integration tests use TestServer and exercise the application limit, without simulating external server enforcement.

Controllers log trace ID, validated workflow identity, counts, outcome and elapsed time. Request bodies and handler values are excluded. Use local development only. No authentication, storage, remote calls, task execution or scheduling is provided.

See [solution boundaries](../adr/0001-initial-solution-boundaries.md), [domain decisions](../adr/0002-workflow-definitions.md), [graph decisions](../adr/0003-effective-graph.md) and [HTTP decisions](../adr/0004-workflow-api.md).
