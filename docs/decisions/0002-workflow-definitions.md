# ADR 0002 — Workflow definitions and data contracts

Accepted for Phase 1.

A revision is identified by workflow ID and positive version. Task IDs are scoped to that revision. Validated factories return Result values so callers can collect independent field errors without exceptions. Immutable collections and cloned JSON cost memory but keep caller mutations and document disposal from changing a definition. A successful factory establishes local invariants. The planner checks cross-references and cycles.

Namespaced task type strings keep new operations independent of the planner. A future registry will resolve a type to a handler that interprets its own configuration. This permits custom types today but leaves handler availability and configuration semantics unchecked. Configuration should reference connections by logical name.

Structured literal, parameter and task-output bindings make data dependencies visible without an expression parser. Literal null is intentional. Parameter defaults must match their declared type. A missing runtime value must eventually be handled explicitly. Output names are dynamic, so producer existence can be checked now while actual output availability remains unknown. Future small JSON results can travel inline. Large datasets should travel as logical artifact references with metadata. Storage, credentials, publication and execution are deferred.
