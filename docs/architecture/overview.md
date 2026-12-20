# Architecture overview

FlowEngine is a .NET 10 modular monolith. One API process maps JSON into an immutable definition, validates its effective graph and returns a plan or validation summary. Each request stands alone.

| Project | Responsibility | Direct project references |
|---|---|---|
| Contracts | HTTP request and response DTOs | None |
| Domain | Definitions, binding variants, artifact identities, execution snapshots, transitions and validation results | None |
| Application | Planner, execution and handler and storage interfaces, limits and immutable plans | Domain |
| Engine | Graph construction, planning, scheduling, admission, data flow, publication and retention | Application, Domain |
| Infrastructure | Keyed handler registration, scoped resolution and filesystem artifacts | Application, Domain |
| Api | Controllers, mapping, configuration, logging and composition | Contracts, Application, Engine, Infrastructure |

## Request lifecycle

1. The host checks request size and media type. The MVC input formatter rejects malformed JSON, unknown fields and duplicate keys. Strict parsing also applies inside arbitrary JSON objects, where handler-defined field names are allowed.
2. The mapper checks schema version and inexpensive limits before constructing domain objects. It distinguishes omitted fields from explicit nulls. Factories validate local constraints and copy JSON. Duplicate task IDs block graph construction.
3. The [planner](workflow-planning.md) resolves references and produces a deterministic plan. The response mapper returns a validation summary or the public graph. See the [domain model](domain-model.md) for definition invariants.

## Internal execution

The host starts a single [execution manager](execution-engine.md). It admits work to a bounded FIFO queue. Each worker runs a sequential coordinator. The coordinator resolves [inputs and outputs](runtime-data-flow.md) and controls [artifact publication](artifact-system.md). Cancellation and final workflow publication share a lock. See [decision records](../decisions/README.md) for rationale.

## Operational boundaries

Positive limits are checked at startup. Defaults are provisional. The application checks Content-Length when present and buffers each workflow request up to the configured maximum. Newtonsoft.Json maps the validated JSON into contract DTOs. Domain objects clone mutable JSON tokens on input and access. Configure hosting and proxy limits separately. A server or proxy may reject requests before the application can produce its custom Problem Details. Integration tests use TestServer and exercise the application limit, without simulating external server enforcement.

Controllers log trace ID, validated workflow identity, counts, outcome and elapsed time. Request bodies and handler values are excluded. Use local development only. The API provides no authentication, durable storage, remote calls or execution routes.
