# Approved Step 2.5 specification

> Original implementation instructions and acceptance baseline. Paths were updated during relocation. For current work see [status](../../STATUS.md).

Implement FlowEngine Phase 2B — Step 2.5:
Runtime Data Flow and Minimal Artifact Subsystem.

This is an implementation task. Complete all three implementation
batches described below.

The architectural and behavioural decisions in this specification
have already been made. Do not redesign them, substitute alternative
approaches, or expand the scope independently.

Preserve the existing architecture, naming conventions, public
contracts, dependency direction and execution lifecycle guarantees.

Where an existing abstraction satisfies this specification, extend
or reuse it instead of creating a competing abstraction.

============================================================
0. REPOSITORY CONTEXT AND INITIAL INSPECTION
============================================================

Before modifying any files, read:

1. AGENTS.md
2. README.md
3. docs/specifications/phase-02/specification.md
4. docs/history/phase-02.md
5. docs/architecture/execution-engine.md
6. docs/architecture/overview.md
7. docs/ROADMAP.md
8. docs/guides/workflows.md
9. All relevant ADRs under docs/decisions/
10. docs/guides/getting-started.md
11. .github/workflows/ci.yml

Inspect the actual implementations and associated tests for:

- IExecutionManager
- IExecutionHandle
- WorkflowDefinition
- WorkflowTask
- WorkflowParameterDefinition
- JsonValues
- IRuntimeInputs
- Existing literal input resolver
- Runtime execution coordinator
- Execution scheduler
- Task handler abstractions
- Task handler registry and scoped resolution
- Workflow, task and attempt snapshots
- Cancellation and publication synchronization
- Runtime configuration and dependency injection
- Existing validation, error and result abstractions

Run:

git status --short
git branch --show-current
git log -5 --oneline
git diff
git diff --cached

Preserve existing uncommitted changes.

Work on the current feature branch.

Do not switch branches, commit, push, merge, create releases or
modify GitHub settings.

Establish the baseline using:

dotnet restore FlowEngine.sln
dotnet build FlowEngine.sln -c Release --no-restore
dotnet test FlowEngine.sln -c Release --no-build
dotnet format FlowEngine.sln --verify-no-changes --no-restore

The previously recorded baseline was:

- 56 unit tests
- 83 integration tests
- 139 total tests
- Zero warnings
- Zero errors
- Zero skipped tests

Verify the actual current baseline. Record discrepancies without
assuming the historical results still apply.

Before implementation, persist the approved Step 2.5 specification
under docs/specifications/phase-02/specification.md or a dedicated linked
docs/specifications/phase-02/step-02-05-runtime-data-flow.md.

Preserve the existing Phase 2A specification and implementation
history.

============================================================
1. IMPLEMENTATION SCOPE
============================================================

The following eight subdivisions are approved:

2.5.1 Runtime parameter submission and validation.
2.5.2 Execution context.
2.5.3 Task output storage and retrieval.
2.5.4 Runtime input binding resolution.
2.5.5 Missing values, nulls and failure semantics.
2.5.6 Large payload limits and hybrid data transfer.
2.5.7 Data ownership, isolation and retention.
2.5.8 Minimal artifact subsystem.

Implement in three sequential batches.

Batch A:
    Runtime data flow and inline payload accounting.

Batch B:
    Managed artifact subsystem.

Batch C:
    Lifecycle hardening, integration tests and documentation.

Build and test after every batch.

Do not stop after generating a plan.
Do not stop after completing Batch A.
Continue through all three batches unless a genuine blocker
prevents further work.

============================================================
2. EXISTING ARCHITECTURAL GUARANTEES
============================================================

Preserve the following:

- .NET 10.
- Existing modular monolith architecture.
- Existing solution and project boundaries.
- Newtonsoft.Json and JToken-based JSON representation.
- Immutable domain definitions.
- Existing Result<T> and structured validation conventions.
- Ordinal, case-sensitive identifier comparison.
- Deterministic DAG planning.
- Existing explicit and inferred dependency semantics.
- Existing incremental scheduler.
- Existing allSucceeded and allCompleted triggers.
- Independent branch execution after failure.
- Sequential task execution within an individual workflow.
- Existing bounded concurrent workflow execution.
- Existing bounded FIFO admission.
- Existing fixed worker pool.
- Existing single-writer workflow coordinator.
- Existing keyed dependency injection handler registration.
- Existing task-scoped dependency injection lifecycle.
- Cooperative cancellation.
- Existing failure-over-cancellation precedence.
- Existing terminal state immutability.
- Existing UTC TimeProvider usage.
- Existing UUIDv7 identity conventions.
- Existing worker recovery and scope cleanup guarantees.
- Existing handling of final publication failures.

Do not replace the scheduler.
Do not introduce a second execution manager.
Do not introduce another independent mutable execution state.
Do not replace the existing graph planner.
Do not introduce additional production infrastructure dependencies
without a concrete requirement.

============================================================
3. PROJECT RESPONSIBILITIES
============================================================

Maintain project responsibilities as follows.

FlowEngine.Domain:

- Immutable value objects.
- Artifact identity and metadata models.
- Runtime parameter and output value invariants where appropriate.
- Existing execution state and validation abstractions.

FlowEngine.Application:

- Execution submission contracts.
- Runtime parameter abstractions.
- Runtime input resolution interfaces.
- Output reading abstractions.
- Artifact provider interfaces.
- Restricted task artifact access interfaces.
- Configuration abstractions where consistent with existing code.

FlowEngine.Engine:

- Runtime parameter validation and resolution.
- Execution-scoped runtime context.
- Task input binding resolution.
- Coordinator-owned output publication.
- Task artifact authorization.
- Artifact publication orchestration.
- Execution lifecycle and resource accounting coordination.

FlowEngine.Infrastructure:

- Filesystem artifact provider.
- Physical storage operations.
- Storage root ownership.
- Filesystem streaming.
- Physical storage quota enforcement.
- File cleanup implementation.
- Dependency injection registration.

FlowEngine.Api:

- Configuration binding.
- Dependency injection composition.
- Startup integration.
- No new HTTP execution endpoints in this step.

FlowEngine.Contracts:

- Preserve the existing Phase 1 HTTP contracts.
- Do not introduce public execution HTTP DTOs yet.

Do not introduce circular project references.

Do not introduce direct filesystem operations into Domain.

Engine must depend on storage abstractions rather than concrete
filesystem implementations.

============================================================
BATCH A — RUNTIME DATA FLOW
============================================================

============================================================
4. STEP 2.5.1 — EXECUTION REQUEST AND PARAMETERS
============================================================

Introduce a dedicated immutable workflow execution request model.

Conceptual shape:

WorkflowExecutionRequest
    WorkflowDefinition Definition
    JsonValues Parameters

Use the existing immutable JSON collection abstraction wherever
possible.

The execution manager must support submission of:

- A workflow definition.
- Runtime parameter values.
- An optional cancellation token.

Preserve the existing Submit(WorkflowDefinition, CancellationToken)
entry point for backward compatibility.

The existing entry point must delegate through the new submission
path using an empty runtime parameter collection.

Do not duplicate submission, planning or admission logic.

The existing Result<IExecutionHandle> semantics must be preserved.

Runtime parameters must be validated and resolved before queue
admission.

Invalid parameters must never consume execution queue capacity,
create execution attempts or invoke handlers.

------------------------------------------------------------
4.1 Parameter precedence
------------------------------------------------------------

Apply the following precedence:

1. Explicitly supplied runtime parameter value.
2. Workflow parameter default.
3. Absent value when optional and no default exists.

A missing required parameter is a submission failure.

An omitted optional parameter without a default remains absent.

Never automatically convert an absent parameter to JSON null.

Never automatically substitute CLR default values.

------------------------------------------------------------
4.2 Type validation
------------------------------------------------------------

Reuse the existing WorkflowParameterDefinition type validation
semantics.

Refactor shared type matching into a reusable internal/domain
implementation when necessary.

Do not independently duplicate the validation algorithm.

Supported types remain:

- String
- Integer
- Number
- Boolean
- Object
- Array

Integer:
    JSON integer token within signed 64-bit range.

Number:
    JSON integer or floating-point token representing a finite
    number within supported double range.

Boolean:
    JSON boolean token only.

String:
    JSON string token only.

Object:
    JSON object token only.

Array:
    JSON array token only.

Reject implicit conversions.

Examples:

Integer + 1000          => valid
Integer + "1000"        => invalid
Integer + 1000.0        => invalid
Integer + 1000.5        => invalid
Number + 1000           => valid
Number + 1000.5         => valid
Boolean + "true"        => invalid
Boolean + true          => valid

Reject explicit JSON null runtime parameter values.

Preserve nested null values inside valid JSON arrays and objects.

Reject runtime token types outside the supported JSON value model.

Do not change existing Phase 1 parameter default rules.

------------------------------------------------------------
4.3 Parameter identity and errors
------------------------------------------------------------

Parameter names are ordinal and case-sensitive.

Reject unknown runtime parameter names.

Aggregate expected validation errors within the existing configured
validation error limit.

Return stable structured error codes:

parameter_required
parameter_unknown
parameter_type_mismatch
parameter_null_not_allowed
runtime_parameter_limit_exceeded

Reuse existing equivalent error codes when preserving compatibility
requires it and document the mapping.

Do not include raw supplied parameter values in error messages.

Use deterministic ordinal diagnostic ordering.

------------------------------------------------------------
4.4 Isolation
------------------------------------------------------------

Resolve parameter defaults once during submission.

The accepted execution must own an immutable resolved parameter
collection.

Caller modifications after submission must not affect execution.

Two executions of the same WorkflowDefinition must never share
mutable parameter values.

The caller's submission cancellation token must retain its existing
lifetime semantics and must not become the execution cancellation
token after acceptance.

============================================================
5. STEP 2.5.2 — EXECUTION CONTEXT
============================================================

Use a composed execution-scoped runtime context.

Each accepted workflow execution owns:

- Execution identity.
- Its immutable workflow definition.
- Its immutable execution plan.
- Resolved immutable runtime parameters.
- Task output access.
- Runtime payload accounting.
- Managed artifact ownership tracking.
- Existing execution lifecycle state.

Reuse existing runtime execution state ownership.

Do not duplicate workflow/task/attempt state in a new model.

The runtime context must not be a general-purpose service locator.

Maintain one logical workflow context per execution.

Maintain a restricted task context per task attempt.

Task handlers may access:

- Execution identity.
- Workflow identity and version.
- Their own task identity.
- Their own attempt identity.
- Their own configuration.
- Their resolved input collection.
- Cancellation facilities.
- Explicitly injected dependencies.
- Restricted task artifact capabilities introduced in Batch B.

Task handlers must not receive:

- Mutable workflow parameters.
- The workflow scheduler.
- The execution manager.
- An unrestricted output store.
- An unrestricted artifact store.
- Arbitrary access to unrelated task outputs.
- Mutable workflow execution state.

Preserve single-writer coordinator ownership.

Handlers return results.

The coordinator decides whether outputs are published.

============================================================
6. STEP 2.5.3 — TASK OUTPUT STORAGE
============================================================

Implement execution-scoped named output lookup.

Logical output identity:

    ExecutionId + ProducerTaskId + OutputName

Within an execution-scoped store:

    ProducerTaskId + OutputName

Use ordinal case-sensitive comparison.

Use task-grouped output collections.

Conceptual representation:

    Dictionary<string, JsonValues>

Reuse existing immutable task result and snapshot structures.

Avoid storing multiple independent authoritative copies of the same
published output collection.

A read-only projection or index over existing successful task results
is preferred when it satisfies lookup performance and lifecycle
requirements.

------------------------------------------------------------
6.1 Read and write ownership
------------------------------------------------------------

Expose a read-only output lookup capability to the input resolver.

Conceptual operations:

TryGetOutput(taskId, outputName, out value)
TryGetOutputs(taskId, out outputs)

Keep publication authority internal to the coordinator.

Do not expose output publication operations to task handlers.

Expected missing values are represented through non-throwing
lookups.

A published JSON null must remain distinguishable from a missing
output.

------------------------------------------------------------
6.2 Publication rules
------------------------------------------------------------

Publish outputs only when:

- Handler execution succeeded.
- Handler scope cleanup succeeded.
- Output collection validation succeeded.
- Payload limits are satisfied.
- Associated managed artifacts have been successfully finalized
  according to Batch B.
- Terminal state publication is allowed by existing execution rules.

Publish all named outputs together.

Do not publish partial collections.

A task that fails, is blocked or is cancelled must not publish
new consumable outputs.

Successful tasks publish at most once.

Duplicate publication is an execution invariant violation.

Preserve successful upstream outputs even if another task fails.

An empty successful output collection is valid.

Do not require static output schemas.

Keep output contracts dynamic-first.

------------------------------------------------------------
6.3 JSON isolation
------------------------------------------------------------

Preserve defensive JSON ownership boundaries.

Mutating handler-owned JSON after result creation or publication
must not modify engine-owned outputs.

Mutating one consumer's resolved inputs must not modify another
consumer's inputs or the producer's published result.

Do not expose internal mutable JToken references.

Avoid unnecessary additional cloning where existing immutable
abstractions already enforce isolation.

============================================================
7. STEP 2.5.4 — INPUT BINDING RESOLUTION
============================================================

Evolve the existing IRuntimeInputs abstraction and literal-only
resolution implementation.

Support exactly the three existing binding sources:

- literal
- parameter
- taskOutput

Do not introduce a new workflow JSON binding type.

Replace ambiguous null-only failure signalling with structured
resolution results.

Conceptual signature:

Result<JsonValues> Resolve(
    WorkflowTask task,
    CancellationToken cancellationToken)

Preserve existing consumers or update all internal consumers and
tests consistently.

------------------------------------------------------------
7.1 Resolution timing
------------------------------------------------------------

Resolve inputs after the scheduler declares a task Ready.

Resolve all inputs before handler invocation and attempt creation.

Maintain the lifecycle:

Pending
    -> Ready
    -> Resolve inputs
    -> Prepare handler
    -> Start attempt
    -> Running
    -> Terminal state

An input resolution failure must:

- Fail task preparation.
- Create zero task attempts.
- Avoid handler invocation.
- Publish zero outputs.
- Propagate the unsuccessful terminal event through the existing
  scheduler.

Do not change scheduler readiness rules.

------------------------------------------------------------
7.2 Binding implementation
------------------------------------------------------------

Literal:

    Resolve the complete literal JSON value.
    Preserve explicit JSON null.

Parameter:

    Lookup the named resolved runtime parameter.
    Preserve its actual JSON type.
    Fail preparation if the parameter is absent.

TaskOutput:

    Lookup the named output of the specified producer task.
    Use only published outputs from this execution.
    Preserve the complete JSON value and JSON type.

The resolver must not:

- Dynamically introduce dependencies.
- Reschedule producers.
- Poll for values.
- Wait for producer execution.
- Perform handler-specific type conversion.
- Interpret expression strings.
- Traverse nested property paths.
- Automatically materialize referenced artifacts.

------------------------------------------------------------
7.3 Deterministic resolution
------------------------------------------------------------

Resolve input names in ordinal order.

Resolve all declared inputs or fail the entire resolution operation.

Do not deliver partially resolved input collections.

Tasks with no declared inputs receive an empty JsonValues
collection.

Aggregate expected binding errors within the configured error limit.

Stop immediately on cancellation or actual engine invariant
violations.

Check cancellation:

- Before starting resolution.
- Between individual binding operations.
- Before returning successful resolved inputs.
- At the existing pre-dispatch cancellation boundaries.

Preserve existing cancellation ordering.

============================================================
8. STEP 2.5.5 — FAILURE SEMANTICS
============================================================

Treat the following values distinctly:

Missing output:
    Lookup unsuccessful.

Explicit JSON null:
    Lookup successful with JSON null.

Empty array:
    Successful value.

Empty object:
    Successful value.

Empty string:
    Successful value.

Zero:
    Successful value.

False:
    Successful value.

Do not silently convert between these states.

------------------------------------------------------------
8.1 Failure behaviour
------------------------------------------------------------

Missing required workflow parameter:
    Reject workflow submission.

Unknown runtime parameter:
    Reject workflow submission.

Explicit null runtime parameter:
    Reject workflow submission.

Absent optional parameter referenced by a task:
    Fail task preparation.

Successful producer missing the requested named output:
    Fail consumer preparation.

Failed producer with allSucceeded consumer:
    Existing scheduler blocks the consumer after all direct
    predecessors reach terminal states.

Failed producer with allCompleted consumer:
    Permit consumer preparation after all direct predecessors
    are terminal.

If that consumer requires unavailable producer output:
    Fail consumer preparation.

Producer still non-terminal when its consumer is incorrectly ready:
    Execution invariant violation.

Preserve existing workflow cancellation semantics.

------------------------------------------------------------
8.2 Runtime diagnostic codes
------------------------------------------------------------

Use structured runtime diagnostics:

parameter_value_missing
task_output_missing
task_output_unavailable
execution_invariant

Include relevant identifiers when supported:

- Consumer task ID.
- Input name.
- Producer task ID.
- Output name.
- Parameter name.

Do not expose actual parameter values, output payloads, physical
paths, credentials or sensitive exception details.

Preserve existing failure-over-cancellation precedence.

A failed task makes the overall execution fail.

Independent branches continue according to existing rules.

Do not introduce PartiallySucceeded.

Do not introduce new task states solely for binding failures.

Do not implement automatic fallback, automatic recovery,
optional task bindings or automatic retries.

============================================================
9. STEP 2.5.6 — INLINE PAYLOAD LIMITS
============================================================

Implement configurable runtime resource limits.

Use the existing configuration conventions and startup options
validation.

Defaults:

MaxRuntimeParameterBytes   = 8388608     (8 MiB)
MaxTaskInputBytes          = 8388608     (8 MiB)
MaxTaskOutputBytes         = 4194304     (4 MiB)
MaxExecutionOutputBytes    = 67108864    (64 MiB)
MaxOutputsPerTask          = 128
MaxRuntimeJsonDepth        = 64

Use long for byte accounting where appropriate.

Validate configuration at startup.

Require positive values.

Prevent arithmetic overflow in cumulative accounting.

------------------------------------------------------------
9.1 Accounting
------------------------------------------------------------

Use deterministic compact UTF-8 JSON serialization size.

Include:

- JSON property names.
- Object and array delimiters.
- Escaped representations.
- JSON null values.
- Nested values.

Use the project's existing Newtonsoft.Json conventions.

Avoid allocating complete serialized strings or byte arrays solely
for measuring payload sizes.

Use bounded/counting serialization where appropriate.

Apply the runtime parameter budget to submitted values and the
final resolved parameter collection including defaults.

Apply task input limits to the complete resolved input collection.

Apply output limits to the complete returned output collection.

Apply cumulative execution output limits to all successfully
published inline outputs of that execution.

Count published outputs once.

Do not count the same stored output again simply because multiple
consumers read it.

Validate output count, output names, supported JSON token types,
depth and size before publication.

Accept values exactly equal to the configured limit.

Reject values exceeding the configured limit.

------------------------------------------------------------
9.2 Failure behaviour
------------------------------------------------------------

Runtime parameter limit exceeded:
    Reject submission.

Resolved input limit exceeded:
    Fail preparation without an execution attempt.

Task output limit exceeded:
    Fail the task and active attempt.

Execution output budget exceeded:
    Fail the producing task and active attempt.

Do not publish rejected outputs.

Use structured codes:

runtime_parameter_limit_exceeded
task_input_limit_exceeded
task_output_limit_exceeded
execution_output_limit_exceeded

Never truncate JSON values.

Never discard selected fields to fit within a budget.

Never automatically spill oversized JSON to disk.

Document that serialized payload limits are logical budgets and
do not provide hard managed-memory isolation.

============================================================
10. BATCH A ACCEPTANCE TESTS
============================================================

Add deterministic unit and integration tests for:

- Backward-compatible workflow submission.
- Required parameter acceptance and rejection.
- Parameter default resolution.
- Explicit parameter override.
- Optional parameter omission.
- Unknown parameter rejection.
- Case-sensitive parameter lookup.
- All six parameter types.
- Invalid type conversion attempts.
- Signed 64-bit integer boundaries.
- Explicit null parameter rejection.
- Nested JSON null preservation.
- Caller mutation after submission.
- Concurrent workflow parameter isolation.
- Literal resolution.
- Parameter resolution.
- Task output resolution.
- Multiple inputs from the same producer.
- Multiple consumers of the same output.
- Identical output names from different producers.
- Empty output collection.
- Missing named output.
- Explicit null output.
- Empty array output.
- Consumer mutation isolation.
- Duplicate publication rejection.
- No attempt on resolution failure.
- allSucceeded blocking.
- allCompleted preparation.
- Failed producer and unavailable output.
- Independent branch continuation.
- Cancellation during preparation.
- Deterministic diagnostic ordering.
- Payload size boundaries.
- Depth limits.
- Output count limits.
- Cumulative output limits.
- UTF-8 multibyte and escaped JSON accounting.

Run Release build, both test projects and formatting verification.

Fix regressions before starting Batch B.

Update the active implementation handoff.

============================================================
BATCH B — MANAGED ARTIFACT SUBSYSTEM
============================================================

============================================================
11. STEP 2.5.8 — ARTIFACT DOMAIN
============================================================

Implement a minimal managed artifact subsystem using a local
filesystem provider.

Use immutable strongly typed artifact models.

Conceptual ArtifactReference:

- Guid ArtifactId
- Guid ExecutionId
- string ProducerTaskId
- Guid ProducerAttemptId
- string ContentType
- long SizeInBytes
- DateTimeOffset CreatedAt

Conceptual ArtifactMetadata:

- Optional human-readable Name
- ContentType

Use existing domain factory/result conventions for validation.

Generate artifact identities using UUIDv7.

Use TimeProvider for UTC creation timestamps.

Derive ownership from the executing engine context.

Measure actual stored byte count.

Never trust supplied execution or producer identities from
handler-controlled JSON.

Human-readable artifact names are metadata only.

Never interpret artifact names as filesystem paths.

============================================================
12. ARTIFACT STORAGE ABSTRACTIONS
============================================================

Define provider-independent storage abstractions in Application.

Conceptual internal provider responsibilities:

- Stage artifact content from a Stream.
- Open authorized stored content for reading.
- Finalize staged content.
- Delete managed artifacts.
- Clean abandoned managed storage.
- Provide storage accounting where required.

Implement the provider in Infrastructure.

Keep artifact lifecycle and publication policy under Engine
ownership.

Introduce a restricted per-task artifact capability.

Conceptual handler API:

ITaskArtifacts

CreateAsync(
    Stream content,
    ArtifactMetadata metadata,
    CancellationToken cancellationToken)

OpenReadAsync(
    ArtifactReference reference,
    CancellationToken cancellationToken)

Adapt signatures to existing Result<T> and handler conventions.

Handlers must not receive unrestricted artifact provider access
through the normal execution context.

Do not expose provider paths to task handlers.

Do not allow handler-controlled ownership assignment.

Do not allow handlers to independently commit or delete managed
artifacts.

Bind task-scoped artifact operations to the current execution,
task and attempt.

Do not represent these restrictions as sandboxing untrusted .NET
handler code. Registered handlers remain trusted application code.

============================================================
13. ARTIFACT REFERENCES AND JSON OUTPUTS
============================================================

Use the existing named JSON output model.

Do not introduce a fourth binding source.

Canonical managed artifact reference envelope:

{
  "kind": "flowengine.artifact",
  "artifactId": "<UUID>"
}

The envelope contains exactly these two fields.

Provide shared helpers to create and parse this representation.

Recognize the reserved kind using ordinal comparison.

For this implementation, recognize managed references only when
the envelope is the complete value of a named output or resolved
task input.

Do not recursively interpret arbitrary nested JSON objects as
managed artifact references.

Require valid artifact identifiers.

Reject malformed reserved envelopes during output validation.

Ordinary JSON objects, including externally defined reference
objects, retain their normal JSON semantics.

The artifact catalogue remains authoritative for metadata and
ownership.

JSON possession alone must not grant read authorization.

------------------------------------------------------------
13.1 Read authorization
------------------------------------------------------------

A task may open an artifact only when:

1. The artifact belongs to the current execution.
2. The artifact is published.
3. The artifact exists in authoritative managed storage tracking.
4. The reference was delivered through a declared taskOutput
   binding from an authorized producer result.
5. The current task attempt is active.
6. The artifact has not expired or entered deletion.

Do not authorize artifact access based on a literal or runtime
parameter that merely resembles an artifact reference.

Preserve binding provenance internally where necessary.

Do not expose unrestricted artifact enumeration.

Allow forwarding a previously authorized published reference
through a task's own successful named output.

Forwarding must not change original artifact ownership.

Do not permit forwarding an arbitrary guessed reference.

============================================================
14. ARTIFACT PUBLICATION LIFECYCLE
============================================================

Use these logical lifecycle states:

Writing
Staged
Published
PendingDeletion
Deleted

Implement the lifecycle using in-memory metadata and filesystem
operations. A persistent artifact catalogue is out of scope.

------------------------------------------------------------
14.1 Writing and staging
------------------------------------------------------------

When a task creates an artifact:

1. Validate the current attempt and metadata.
2. Allocate a new UUIDv7 artifact identity.
3. Reserve required count and storage capacity.
4. Create a unique temporary managed file.
5. Stream data incrementally.
6. Check cancellation and quotas during transfer.
7. Flush and close the temporary storage stream.
8. Register the completed artifact as staged.
9. Return its immutable reference.

A staged artifact is not available to downstream tasks.

A successful file write alone does not publish an artifact.

------------------------------------------------------------
14.2 Successful task publication
------------------------------------------------------------

After a handler returns a successful result:

1. Capture the returned output collection safely.
2. Complete existing handler scope cleanup.
3. Validate output names, depth, quotas and JSON structure.
4. Identify managed artifact reference envelopes.
5. Verify newly created artifacts belong to the current attempt.
6. Verify forwarded references were authorized task inputs.
7. Validate cumulative output budget.
8. Finalize all newly referenced staged artifacts.
9. Publish artifact visibility, task outputs and terminal task
   success as one consistent engine-level operation.
10. Notify the scheduler only after successful publication.
11. Clean unused staged artifacts.

Maintain attempt artifact tracking beyond handler scope disposal
until the coordinator completes publication or rollback.

Do not let disposal of the handler capability prematurely delete
artifacts awaiting publication.

Only referenced artifacts are published.

Unreferenced staged artifacts are discarded.

------------------------------------------------------------
14.3 Failure and rollback
------------------------------------------------------------

If any stage of publication fails:

- Withhold the entire task output collection.
- Do not expose any newly produced artifacts.
- Roll back or compensate newly finalized files.
- Clean staged and unused artifacts.
- Preserve previously published upstream artifacts.
- Fail the task and attempt through existing failure conventions.
- Preserve existing cancellation and publication ordering.

Physical filesystem operations across multiple files are not a
durable transaction.

Guarantee atomic visibility through FlowEngine's authoritative
publication state.

Handle partial physical commit failure using compensating cleanup.

Avoid filesystem I/O while holding the execution manager's global
admission/cancellation/publication lock.

Use the existing ordering guarantees when resolving cancellation
races.

============================================================
15. FILESYSTEM PROVIDER
============================================================

Implement FileSystemArtifactStore in Infrastructure.

Use a configurable, dedicated engine-managed storage root.

Suggested layout:

artifacts/
    .flowengine-store
    .lock
    executions/
        {executionId}/
            {taskId}/
                {artifactId}.staging
                {artifactId}.artifact

Physical paths must be generated internally.

Validate storage root and generated path containment.

Reject directory indirections or filesystem links that could
redirect managed operations outside the owned storage area.

Do not accept arbitrary physical paths from handlers.

Do not expose physical paths through public errors or domain
references.

Never overwrite an existing artifact.

Use unique file creation semantics.

Use same-filesystem staging and finalization operations.

Add the default local managed artifact storage directory to
.gitignore without ignoring unrelated source directories.

Do not place managed artifacts inside application source or
build output folders by default.

------------------------------------------------------------
15.1 Root ownership and startup
------------------------------------------------------------

At initialization:

- Resolve the configured root.
- Confirm it is safe for managed storage.
- Initialize a new root only when appropriate.
- Reject an existing nonempty unmarked directory.
- Acquire exclusive instance ownership before managed cleanup.
- Validate or establish an explicit store ownership marker.
- Reject unsafe, malformed or incompatible ownership markers.
- Clean abandoned data only inside validated engine-owned
  managed namespaces.
- Do not delete unknown unrelated files.
- Reconcile storage quota accounting before accepting writes.

Prevent two application instances from operating on the same
managed storage root simultaneously.

Ensure startup failures release any acquired resources.

Do not blindly recursively delete a configured parent directory.

Do not silently assume ownership of pre-existing user files.

Use isolated storage roots in integration tests.

============================================================
16. ARTIFACT STREAMING AND QUOTAS
============================================================

Implement configurable defaults:

MaxArtifactBytes                  = 536870912
MaxExecutionArtifactBytes         = 2147483648
MaxTotalArtifactBytes             = 10737418240
MaxArtifactsPerExecution          = 128
TransferBufferBytes               = 65536

These correspond to:

- 512 MiB per artifact.
- 2 GiB per execution.
- 10 GiB total managed storage.
- 128 artifacts per execution.
- 64 KiB transfer buffer.

Use long for byte counters.

Validate positive configuration values at startup.

Support non-seekable input streams.

Do not require Stream.Length.

Use asynchronous streaming with bounded buffers.

Do not load complete artifacts into byte arrays or memory streams
inside production storage code.

Check cancellation throughout streaming.

------------------------------------------------------------
16.1 Concurrent accounting
------------------------------------------------------------

Enforce storage limits against:

- Active temporary writes.
- Staged artifacts.
- Published artifacts.
- Files awaiting deletion.

Reserve capacity atomically before writing each chunk where total
stream length is unknown.

Enforce per-execution and global quotas across concurrently
running workflows.

Avoid quota oversubscription during concurrent writes.

Never use unchecked arithmetic for quota calculations.

Release unused reservations and reconcile partial writes safely.

Do not release accounted storage for a physical file until
deletion succeeds or its absence is verified.

Account for failed or abandoned temporary files.

Never delete active or retained artifacts solely to satisfy a
new write.

Reject an oversized artifact explicitly.

============================================================
17. STREAM OWNERSHIP
============================================================

Apply the following deterministic ownership model:

Caller-provided source stream:
    Owned by caller.
    Storage provider must not dispose it.

Internal staging and file-writing streams:
    Owned by the provider.

Artifact read stream returned to handler:
    Owned by consuming handler.

Transfer buffers:
    Owned and released by provider.

The restricted task artifact capability must track outstanding
read streams.

Close remaining read streams at attempt completion.

Make stream disposal idempotent.

Prevent new reads once artifact deletion has begun.

Coordinate deletion with existing read stream leases.

Never physically delete resources still being consumed without
following the defined stream lifecycle.

============================================================
18. ARTIFACT ERROR HANDLING
============================================================

Use structured diagnostics:

artifact_not_found
artifact_access_denied
artifact_reference_invalid
artifact_quota_exceeded
artifact_write_failed
artifact_read_failed
artifact_commit_failed
artifact_cleanup_failed

Map expected storage errors through existing safe runtime failure
conventions.

Do not expose raw filesystem exception messages or physical
storage paths to handlers or public execution diagnostics.

Do not crash a workflow worker for recoverable storage failures.

Preserve internal invariant handling for actual inconsistent
engine state.

Propagate requested cancellation through established cancellation
semantics.

Do not classify every OperationCanceledException as requested
workflow cancellation.

============================================================
19. BATCH B ACCEPTANCE TESTS
============================================================

Add deterministic tests covering:

- Artifact UUIDv7 generation.
- Engine-assigned ownership.
- Actual byte size accounting.
- Successful stream round-trip.
- Empty artifact.
- Non-seekable source streams.
- Multi-buffer streaming.
- Source stream remains caller-owned.
- Consumer stream disposal.
- Abandoned reader cleanup.
- Exact artifact size boundary.
- Per-artifact quota exceeded.
- Per-execution quota exceeded.
- Artifact count exceeded.
- Global storage limit exceeded.
- Concurrent quota reservation.
- Cancellation during writes.
- Partial write failure.
- Staged artifacts inaccessible to downstream tasks.
- Successful artifact publication.
- Unused staged artifact removal.
- Failed handler cleanup.
- Failed producer artifact rollback.
- Multi-artifact partial commit failure.
- Forwarding authorized upstream artifacts.
- Unauthorized reference forwarding.
- Forged literal reference rejection.
- Forged runtime parameter reference rejection.
- Cross-execution access rejection.
- Repeated deletion.
- Read/delete lifecycle coordination.
- Startup ownership validation.
- Nonempty unmarked directory rejection.
- Exclusive filesystem root ownership.
- Abandoned managed artifact cleanup.
- Preservation of unrelated files.
- Unsafe directory indirection protection.

Use small configurable test quotas.

Do not create actual multi-gigabyte test files.

Do not rely on timing sleeps for concurrency tests.

Use deterministic barriers, controlled streams, test doubles,
TaskCompletionSource and existing test conventions.

Run Release build, both test projects and format verification.

Fix regressions before starting Batch C.

Update the active implementation handoff.

============================================================
BATCH C — OWNERSHIP, CLEANUP AND HARDENING
============================================================

============================================================
20. STEP 2.5.7 — RESOURCE LIFETIME
============================================================

Maintain hierarchical ownership.

Runtime parameters:
    Retain only during active execution.
    Release engine-owned parameter references at terminal completion
    where existing object ownership permits.

Resolved inputs:
    Retain only for task preparation and attempt execution.

Published task outputs:
    Retain throughout active execution.

Execution scheduling resources:
    Release after terminal completion.

Successful upstream outputs:
    Preserve in final execution results regardless of later workflow
    failure or cancellation.

Unpublished task results:
    Never expose them.

Managed artifacts:
    Follow execution-scoped ownership and retention.

External resources:
    Never delete automatically.

Preserve existing execution snapshot immutability.

Do not forcibly invalidate JSON snapshots already returned to callers.

Do not introduce dependency-count-based early output eviction in
this implementation.

------------------------------------------------------------
20.1 Temporary retention behaviour before Step 2.8
------------------------------------------------------------

A complete execution history repository is explicitly deferred
to Step 2.8.

Do not implement historical execution REST APIs or persistent
execution lookup in this step.

Until Step 2.8 exists, provide a minimal bounded artifact lifecycle
tracker for completed executions that own managed artifacts.

Use the following temporary retention defaults:

Completed artifact retention TTL:
    60 minutes from execution completion.

Maximum retained completed artifact-owning executions:
    100.

Cleanup interval:
    60 seconds.

Global managed disk quota:
    Existing configured artifact storage limit.

Track only the ownership and lifecycle metadata necessary for
artifact cleanup.

Do not store duplicate workflow execution snapshots in the artifact
lifecycle tracker.

Evict oldest completed artifact-owning executions first.

Use completion sequence as deterministic tie-breaker when completion
timestamps are equal.

Enforce count limits at completion.

Never evict active workflow artifacts.

Expire artifact access before physical deletion.

Provide an internal lifecycle boundary that can later be invoked
by the Step 2.8 execution repository.

When Step 2.8 is implemented, the execution repository becomes the
authoritative history retention owner.

Document the intended future execution history defaults:

- CompletedExecutionTtl = 60 minutes.
- MaxCompletedExecutions = 100.
- MaxRetainedOutputBytes = 256 MiB.
- CleanupInterval = 60 seconds.

Do not implement the complete output history retention repository
during this task.

------------------------------------------------------------
20.2 Cleanup failure handling
------------------------------------------------------------

Cleanup must be idempotent.

Use bounded retry behaviour for transient cleanup failures.

Use at most three automatic retry attempts per cleanup cycle with
cancellation-aware delays or deterministic scheduled retries.

Avoid unbounded tight retry loops.

Retain failed-deletion accounting.

Record safe diagnostics with execution and artifact identity.

Do not change an already published terminal workflow outcome
because later retention cleanup fails.

Maintain retriable cleanup tracking for resources that remain on
disk.

Ensure orderly shutdown cancels background cleanup work and
releases storage root ownership after managed operations have
been stopped safely.

Do not implement durable recovery.

============================================================
21. INTEGRATION AND REGRESSION TESTING
============================================================

Build an internal end-to-end workflow using deterministic test
handlers.

Scenario A — Inline data flow:

1. Submit workflow with typed parameters.
2. Producer returns named JSON outputs.
3. Consumer resolves parameters and producer outputs.
4. Consumer publishes transformed JSON.
5. Final consumer verifies expected values.
6. Workflow succeeds.

Scenario B — Artifact data flow:

1. Test extraction handler creates a streamed artifact.
2. Handler returns a managed reference.
3. Transformation handler receives it via taskOutput binding.
4. Transformation opens the authorized stream.
5. Transformation creates a new artifact.
6. Final consumer verifies the transformed content.
7. Workflow succeeds.
8. Verify retention and eventual cleanup.

Scenario C — Independent failure:

1. One producer fails.
2. allSucceeded dependent becomes blocked.
3. allCompleted dependent attempts resolution.
4. Missing producer output fails preparation without an attempt.
5. Independent branch completes successfully.
6. Overall workflow fails.
7. Successful upstream outputs and artifacts remain available under
   the approved retention policy.

Scenario D — Concurrent execution isolation:

1. Submit the same workflow definition multiple times.
2. Supply different runtime parameters.
3. Produce identical output names.
4. Produce separate artifacts.
5. Verify strict runtime value and artifact isolation.

Scenario E — Cancellation:

1. Cancel during parameter/input preparation.
2. Cancel during artifact streaming.
3. Cancel during handler execution.
4. Cancel while publication is being prepared.
5. Verify no partial output publication.
6. Verify existing failure and cancellation precedence.
7. Verify temporary artifact cleanup.
8. Verify subsequent workflow execution still succeeds.

Scenario F — Resource limits:

1. Exceed input limits.
2. Exceed output limits.
3. Exceed cumulative execution output limits.
4. Exceed filesystem quotas.
5. Verify no partial publication.
6. Verify worker and coordinator recovery.

Scenario G — Lifecycle:

1. Complete executions that own artifacts.
2. Advance controlled time.
3. Verify expiration.
4. Verify oldest-completed eviction.
5. Verify active executions remain unaffected.
6. Verify existing read stream coordination.
7. Verify failed cleanup does not corrupt lifecycle state.
8. Verify shutdown and subsequent initialization.

Preserve all existing Phase 1 and Phase 2A tests.

Do not delete or weaken existing tests to make the new
implementation pass.

Update existing tests only when their expected behaviour explicitly
changes through this specification.

For example, Phase 2A tests expecting unsupported_binding for
parameter or taskOutput bindings must be updated to validate the
new approved resolution semantics.

============================================================
22. DOCUMENTATION REQUIREMENTS
============================================================

Update the relevant documentation:

- AGENTS.md
- docs/specifications/phase-02/specification.md
- Dedicated Step 2.5 specification if created.
- README.md
- docs/architecture/execution-engine.md
- docs/history/phase-02.md
- docs/architecture/overview.md
- docs/ROADMAP.md
- docs/guides/getting-started.md where applicable.

Add focused design documentation for:

- Runtime parameter resolution.
- Execution-scoped context.
- Output publication and input binding.
- Missing/null/empty semantics.
- Runtime payload accounting.
- Managed artifact lifecycle.
- Filesystem storage ownership.
- Artifact authorization and isolation.
- Temporary retention behaviour.
- Future Step 2.8 integration.

Add ADRs using the next available ADR numbers for:

1. Execution-scoped runtime data flow and immutable publication.
2. Hybrid inline JSON and managed artifact transfer.
3. Ephemeral filesystem artifacts and staged publication.

Follow existing ADR formatting and numbering conventions.

Ensure public documentation distinguishes currently implemented
features from planned capabilities.

Do not claim the execution HTTP API exists.

Do not claim persistent storage or production ETL connectors exist.

Keep v0.1.0 as the released milestone.

Phase 2 and v0.2.0 remain in development.

Update the implementation handoff after each meaningful batch.

Each handoff entry must record:

- Date.
- Starting revision.
- Completed scope.
- Important architectural decisions.
- Relevant files changed.
- Problems encountered and resolutions.
- Build and test results.
- Remaining limitations.
- Exact next implementation step.

Do not overwrite existing history.

============================================================
23. EXPLICITLY OUT OF SCOPE
============================================================

Do not implement:

- Step 2.6 general failure policy redesign.
- Step 2.7 broader cancellation redesign.
- Step 2.8 complete execution history repository.
- Step 2.9 execution REST API.
- Step 2.10 production built-in handlers.
- Public artifact upload or download endpoints.
- Database persistence.
- Entity Framework integration.
- Cloud storage providers.
- Distributed workers.
- Parallel tasks within a workflow.
- Automatic retries.
- Task timeouts.
- Workflow scheduling.
- Conditional branching.
- Optional task input bindings.
- Fallback bindings.
- Expression evaluation.
- Nested JSON path expressions.
- Automatic disk spilling.
- Cross-execution caching.
- Artifact deduplication.
- Artifact compression.
- Durable artifact catalogues.
- Durable crash recovery.
- Engine-managed streaming between simultaneously executing tasks.
- Authentication or authorization systems beyond the approved
  internal artifact access restrictions.
- Production database or ETL connectors.
- Frontend development.
- Release or GitHub configuration changes.

Do not add placeholder implementations for future capabilities.

Do not introduce speculative generic frameworks or unused
abstractions.

Do not redesign existing code unrelated to Step 2.5.

============================================================
24. CODE QUALITY REQUIREMENTS
============================================================

Follow existing project conventions.

- Nullable reference types.
- Strong domain invariants.
- Small cohesive classes.
- Separate files for independently meaningful responsibilities.
- Explicit ownership of disposable resources.
- Async APIs for asynchronous filesystem operations.
- Cancellation-aware asynchronous operations.
- Avoid sync-over-async.
- Avoid fire-and-forget operations without lifecycle ownership.
- Avoid unnecessary Task.Run usage.
- Avoid unnecessary global or static mutable state.
- Avoid unnecessary locking.
- Maintain deterministic ordering.
- Avoid unnecessary JSON serialization and cloning.
- Preserve handler and worker scope disposal.
- No silent exception swallowing.
- No sensitive payload logging.
- No raw storage paths in externally observable diagnostics.
- No arbitrary delay-based synchronization in tests.
- No unrelated dependency upgrades.

Prefer existing .NET and repository libraries.

Do not introduce new third-party packages unless the requirement
cannot reasonably be met with existing dependencies.

If an existing implementation differs from an illustrative
signature in this specification, preserve repository consistency
while implementing the explicitly required behaviour.

Document material signature adaptations.

Do not independently change behavioural decisions.

============================================================
25. FINAL VERIFICATION
============================================================

Run:

dotnet restore FlowEngine.sln

dotnet build FlowEngine.sln -c Release --no-restore

dotnet test FlowEngine.sln -c Release --no-build

dotnet format FlowEngine.sln --verify-no-changes --no-restore

git diff --check

git status --short

Review the actual final diff and all untracked implementation files.

Verify:

- All existing relevant tests continue to pass.
- All new tests pass.
- No unexpected skipped tests.
- No new build warnings.
- No compilation errors.
- Formatting verification passes.
- No generated artifact files are included.
- No temporary files or test storage directories are committed.
- No secrets are present.
- No accidental API contract changes.
- No undocumented changes to execution semantics.
- No unrelated project or dependency modifications.
- No changes outside the approved implementation scope.

Perform a final implementation self-review.

Specifically examine:

1. Concurrent workflow isolation.
2. Mutable JSON aliasing.
3. Duplicate publication.
4. Completion versus cancellation races.
5. Handler disposal failures.
6. Partial artifact commit failure.
7. Artifact authorization and ownership.
8. File stream leaks.
9. Storage quota accounting under concurrency.
10. Cleanup retry and shutdown behaviour.
11. Existing scheduler and worker recovery behaviour.
12. Retention of active versus completed resources.
13. Accidental retention of execution-only objects.
14. Documentation consistency.

Fix issues discovered during this review and rerun affected
verification commands.

============================================================
26. REQUIRED FINAL RESPONSE
============================================================

After completing the implementation, provide:

1. Summary of implementation.

2. Completion status for every subdivision:
   - 2.5.1
   - 2.5.2
   - 2.5.3
   - 2.5.4
   - 2.5.5
   - 2.5.6
   - 2.5.7
   - 2.5.8

3. Batch A, B and C completion status.

4. New and modified files grouped by project.

5. Important architectural decisions and any necessary deviations
   from illustrative signatures.

6. Configuration options and defaults introduced.

7. Baseline versus final test counts:
   - Unit tests.
   - Integration tests.
   - Total tests.
   - Failed tests.
   - Skipped tests.
   - Warnings and errors.

8. Actual verification commands and results.

9. Known limitations and unresolved issues.

10. Remaining work explicitly deferred to later phases.

11. Recommended next step:
    Phase 2B — Step 2.6 Failure Handling Refinement.

12. Suggested conventional commit message and pull request
    description.

Do not commit or push changes.

Do not report a successful verification command unless it was
actually executed successfully.

Do not claim Step 2.5 is complete if required functionality or
acceptance tests remain unfinished.

Begin implementation now.
