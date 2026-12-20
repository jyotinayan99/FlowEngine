# Domain model

A workflow ID and positive version identify an immutable revision. The document schema version and HTTP route version evolve independently. WorkflowDefinition owns parameter definitions and a nonempty collection of tasks with unique, revision-local IDs.

WorkflowParameterDefinition declares a string, signed 64-bit integer, finite number, boolean, object or array. A required parameter cannot have a default. Defaults must be non-null and match the declared type. See [runtime resolution](runtime-data-flow.md) for omitted values.

WorkflowTask owns its namespaced handler type, configuration object, explicit prerequisites, trigger and named inputs. Each input is a literal JSON token, a parameter name or a producer task ID and output name. Identifiers compare ordinally. The [workflow guide](../guides/workflows.md) defines the wire format.

Factories return Result values with structured validation errors carrying a code, message and path. Immutable collections and defensive JToken copies protect definitions from caller mutation. Factories enforce local invariants. The [planner](workflow-planning.md) checks references and cycles. [Execution](execution-engine.md) assigns separate UUIDv7 run, task execution and attempt identities.
