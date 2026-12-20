Implement FlowEngine Phase 2B — Step 2.6:
Failure Handling Refinement.

All architectural and behavioural decisions in this specification
have been approved.

Implement the specified behaviour rather than independently
redesigning the failure handling architecture.

Extend existing models, abstractions and execution mechanisms.
Do not introduce competing failure handling systems.

Complete both implementation batches and final verification.

============================================================
0. REPOSITORY CONTEXT AND INITIAL INSPECTION
============================================================

The repository documentation has recently been reorganized.

Start by reading:

- AGENTS.md
- README.md
- docs/STATUS.md
- docs/ROADMAP.md
- docs/README.md
- docs/architecture/overview.md
- docs/architecture/execution-engine.md
- docs/architecture/runtime-data-flow.md
- docs/architecture/artifact-system.md
- Relevant approved Phase 2 specifications.
- Relevant architecture decision records.
- The active Phase 2 implementation history.

Use the actual reorganized repository paths if they differ slightly
from those listed above.

Do not recreate the former AGENTS/ documentation directory.

Inspect the existing implementations of:

- ExecutionFailure
- ExecutionFailure.Errors
- Result<T>
- ValidationError
- TaskExecutionResult
- WorkflowExecution
- TaskExecution
- TaskAttempt
- ExecutionHandle
- ExecutionManager
- Coordinator
- DependencyScheduler
- RuntimeInputs
- RuntimeParameters
- AttemptArtifacts
- ArtifactRetention
- Filesystem artifact provider
- Handler registration and scoped resolution
- Existing diagnostic logging and fallback mechanisms

Inspect existing unit and integration tests covering failures,
cancellation, scheduling, worker recovery and artifact cleanup.

Run:

git status --short
git branch --show-current
git log -5 --oneline
git diff
git diff --cached

Preserve existing uncommitted changes.

Work on the current feature branch.

Do not switch branches, commit, push, merge or create releases.

============================================================
1. ESTABLISH THE IMPLEMENTATION BASELINE
============================================================

Known previous milestone:

- Phase 1 complete and released as v0.1.0.
- Phase 2A complete.
- Step 2.5 complete and merged into main.
- Documentation restructuring complete.
- v0.2.0 remains under development.

Previous recorded verification:

- 71 unit tests.
- 118 integration tests.
- 189 total tests.
- Zero failed tests.
- Zero skipped tests.
- Zero warnings.
- Zero errors.

Verify the actual checkout rather than assuming these numbers
remain unchanged.

Run:

dotnet restore FlowEngine.sln
dotnet build FlowEngine.sln -c Release --no-restore
dotnet test FlowEngine.sln -c Release --no-build
dotnet format FlowEngine.sln --verify-no-changes --no-restore

Record actual baseline results and discrepancies.

Persist this approved specification in:

docs/specifications/phase-02/step-02-06-failure-handling.md

Follow the established documentation conventions.

Do not overwrite approved Step 2.5 specifications or historical
implementation records.

============================================================
2. IMPLEMENTATION SCOPE
============================================================

Implement the following six subdivisions:

2.6.1 Failure classification and taxonomy.
2.6.2 Failure capture and diagnostic contracts.
2.6.3 Failure propagation and execution outcome.
2.6.4 Retry eligibility and recoverability classification.
2.6.5 Infrastructure failures and recovery boundaries.
2.6.6 Failure consistency and acceptance testing.

Implementation batches:

Batch A:
    Failure contracts, classification, recoverability,
    diagnostic aggregation and dependency propagation.

Batch B:
    Infrastructure boundaries, manager fault handling,
    worker recovery, cleanup consistency and regression testing.

Complete Batch A before Batch B.

Run build and tests after each batch.

Do not stop after generating a plan.

============================================================
3. ARCHITECTURAL GUARANTEES TO PRESERVE
============================================================

Preserve:

- .NET 10.
- Existing modular monolith project boundaries.
- Immutable domain models.
- Existing Result<T> conventions.
- Existing structured validation abstractions.
- Newtonsoft.Json usage.
- Ordinal and case-sensitive identity comparison.
- Deterministic DAG planning.
- Existing dependency scheduler.
- Existing allSucceeded and allCompleted triggers.
- Independent branch execution.
- Sequential execution within an individual workflow.
- Existing fixed worker pool.
- Existing bounded admission queue.
- Existing concurrent workflow limits.
- Existing single-writer coordinator.
- Existing handler scope ownership.
- Existing workflow, task and attempt state models.
- Existing UUIDv7 identity conventions.
- Existing UTC TimeProvider usage.
- Existing cancellation ordering.
- Existing failure-over-cancellation precedence.
- Existing terminal state immutability.
- Existing artifact publication guarantees.
- Existing artifact access authorization.
- Existing storage quotas and cleanup accounting.
- Existing completion-handle fault mechanism.

Do not replace the execution manager, coordinator, planner or
dependency scheduler.

Do not create another authoritative source of workflow or task state.

Do not introduce new HTTP endpoints.

============================================================
BATCH A — FAILURE CONTRACTS AND PROPAGATION
============================================================

============================================================
4. STEP 2.6.1 — FAILURE CLASSIFICATION
============================================================

Introduce a centrally defined domain failure category enum.

Required members:

public enum FailureCategory
{
    Unknown = 0,
    Validation,
    Admission,
    InputResolution,
    HandlerResolution,
    Configuration,
    HandlerExecution,
    OutputValidation,
    ResourceLimit,
    Infrastructure,
    Dependency,
    Cleanup,
    EngineInvariant
}

Introduce a separate failure stage enum.

Required members:

public enum FailureStage
{
    Unknown = 0,
    Submission,
    Admission,
    Scheduling,
    InputResolution,
    HandlerResolution,
    HandlerExecution,
    HandlerCleanup,
    OutputValidation,
    OutputPublication,
    ExecutionFinalization,
    RetentionCleanup
}

Category and stage are independent.

Assign the stage according to the actual runtime boundary at which
the failure occurs.

Do not infer the execution stage exclusively from the error code.

Examples:

Artifact quota exceeded during handler execution:
    Category = ResourceLimit
    Stage = HandlerExecution

Artifact commit failure:
    Category = Infrastructure
    Stage = OutputPublication

Missing required runtime input:
    Category = InputResolution
    Stage = InputResolution

Handler scope disposal failure:
    Category = Cleanup
    Stage = HandlerCleanup

============================================================
5. CENTRALIZED ERROR CATALOGUE
============================================================

Centralize engine-defined error codes and their classification.

Reuse existing error codes.

Do not unnecessarily rename public or observable codes.

Use a shared catalogue or equivalent existing domain abstraction.

The catalogue must support deterministic lookup of:

- Error code.
- Default category.
- Default recoverability.

Execution stage is assigned by the actual runtime boundary.

Use ordinal case-sensitive code comparison.

Maintain the following mappings for existing and newly introduced
engine-defined codes.

Code                              Category          Recoverability
-------------------------------------------------------------------
parameter_required                Validation        RequiresIntervention
parameter_unknown                 Validation        RequiresIntervention
parameter_type_mismatch           Validation        RequiresIntervention
parameter_null_not_allowed        Validation        RequiresIntervention
runtime_parameter_limit_exceeded  ResourceLimit     RequiresIntervention
queue_full                        Admission         Transient
unavailable                       Admission         Unknown
parameter_value_missing           InputResolution   RequiresIntervention
task_output_missing               InputResolution   Unknown
task_output_unavailable           InputResolution   Unknown
task_input_limit_exceeded         ResourceLimit     RequiresIntervention
unknown_handler                   HandlerResolution RequiresIntervention
resolution_error                  HandlerResolution Unknown
input_error                       InputResolution   Unknown
handler_error                     HandlerExecution  Unknown
invalid_result                    OutputValidation  Unknown
task_output_limit_exceeded        ResourceLimit     RequiresIntervention
execution_output_limit_exceeded   ResourceLimit     RequiresIntervention
dependency_failed                 Dependency        Unknown
cleanup_error                     Cleanup           Unknown
artifact_not_found                Infrastructure    Unknown
artifact_access_denied            Infrastructure    RequiresIntervention
artifact_reference_invalid        OutputValidation  RequiresIntervention
artifact_quota_exceeded           ResourceLimit     RequiresIntervention
artifact_write_failed             Infrastructure    Unknown
artifact_read_failed              Infrastructure    Unknown
artifact_commit_failed            Infrastructure    Unknown
artifact_cleanup_failed           Cleanup           Unknown
execution_invariant              EngineInvariant   RequiresIntervention
execution_finalization_failed    EngineInvariant   RequiresIntervention

Inspect the actual repository for additional existing codes.

Map additional engine-defined codes according to their existing
semantics using the approved categories.

Preserve existing validation and HTTP error compatibility.

Where an existing code covers multiple causes, retain that code and
use an explicitly documented boundary-specific category when required.

Do not create another independent catalogue for each project.

============================================================
6. STEP 2.6.4 — RECOVERABILITY CLASSIFICATION
============================================================

Introduce:

public enum FailureRecoverability
{
    Unknown = 0,
    Transient,
    Permanent,
    RequiresIntervention
}

Semantics:

Unknown:
    Insufficient information to determine recoverability.

Transient:
    The underlying condition may resolve without intervention.

Permanent:
    Repeating the same operation under unchanged conditions is
    unlikely to succeed.

RequiresIntervention:
    Configuration, resources or external state must change before
    successful execution is reasonably possible.

Engine-owned failures receive catalogue classifications.

Unclassified custom handler failures default to:

Category = HandlerExecution
Recoverability = Unknown

Preserve custom handler error codes.

Handlers may explicitly classify their own supported failure types.

Allow handlers to report these categories:

- Configuration
- HandlerExecution
- OutputValidation
- ResourceLimit
- Infrastructure
- Unknown

Do not allow a handler to claim ownership of engine-reserved
categories such as Admission, Dependency or EngineInvariant.

The runtime boundary assigns the failure stage.

A handler must not supply an arbitrary execution stage.

Preserve existing TaskExecutionResult.Fail(code, message) usage.

Introduce a compatible structured failure construction mechanism
or overload for category and recoverability.

Reject invalid enum values and malformed explicit classifications.

For legacy custom handlers returning a code equal to an
engine-reserved code, preserve the code for compatibility but classify
the failure according to the actual handler boundary.

Never allow a custom string code to trigger engine-level shutdown,
invariant handling or another control-flow policy by itself.

Actual engine ownership and execution boundary determine scope.

Do not implement IsRetryable.

Do not introduce automatic retries.

Do not introduce retry-related execution states.

Do not add inactive retry configuration options.

Recoverability is diagnostic information only.

A Transient failure still results in normal failure behaviour with
exactly the existing number of task attempts.

Document:

- Recoverability is independent of task retry safety.
- Task retry safety is independent of retry policy.
- Idempotency guarantees will be designed with actual retries.
- A task attempt ID is not a stable logical operation idempotency key.
- Future attempts must preserve upstream output isolation.
- Actual retry execution remains deferred.

============================================================
7. STEP 2.6.2 — EXECUTION FAILURE MODEL
============================================================

Extend the existing immutable ExecutionFailure model.

Required conceptual fields:

- Code
- Message
- Category
- Stage
- Recoverability
- Existing validation or binding Errors collection
- RelatedFailures collection
- ErrorsTruncated indicator
- RelatedFailuresTruncated indicator

Preserve existing API compatibility where practical.

Do not introduce a competing primary failure model.

Introduce a lightweight immutable related failure diagnostic
representation.

Related failure diagnostics contain:

- Code
- Message
- Category
- Stage
- Recoverability

Related diagnostics must not recursively contain complete related
failure trees.

Reuse existing immutable collection conventions.

Defensively copy caller-supplied collections.

Do not expose mutable internal diagnostic state.

Do not duplicate execution ID, task ID, attempt ID and timestamps
inside every failure when these already exist in the owning snapshot.

Include additional contextual identifiers only when needed to
identify the specific failure cause.

Operational logging may attach execution context.

============================================================
8. DIAGNOSTIC RESOURCE LIMITS
============================================================

Reuse the existing configured validation error limit.

Current default:
    MaxValidationErrors = 100

Introduce execution diagnostic limits following existing options
conventions:

MaxRelatedFailures = 16
MaxFailureCodeLength = 128
MaxFailureMessageLength = 2048
MaxDependencyFailureDetails = 100

Validate configuration at application startup.

Require positive limits.

Limits are measured in UTF-16 code units for code and message
strings.

Use bounded diagnostic collections.

Preserve primary failure first.

Preserve related failures in capture order.

When related failure capacity is exceeded:

- Retain the earliest related diagnostics up to the limit.
- Set RelatedFailuresTruncated to true.
- Do not recursively nest dropped diagnostics.

When expected validation error detail capacity is exceeded:

- Set ErrorsTruncated to true.
- Preserve the configured bounded error collection.
- Do not infer that errors were truncated merely because the
  collection count equals its maximum.
- Propagate actual truncation information from the source where
  necessary.

Do not silently truncate an error identifier into a different code.

If a handler supplies an invalid or oversized code:

- Classify it as an invalid handler failure result.
- Use the existing invalid_result code.
- Preserve safe task failure behaviour.

Bound oversized handler-supplied safe messages by truncating to the
configured message limit.

Do not split a UTF-16 surrogate pair at the truncation boundary.

Diagnostic construction failures must not hide the original
execution failure or crash a worker.

============================================================
9. SAFE EXCEPTION AND DIAGNOSTIC HANDLING
============================================================

Preserve the existing safe execution logging approach.

Unexpected exception information must not automatically appear
in execution snapshots or public failure messages.

Do not expose:

- Raw exception messages.
- Stack traces.
- Database connection strings.
- Credentials.
- Tokens.
- Raw input or output payloads.
- Physical storage paths.
- Sensitive external service responses.

For unexpected handler exceptions:

Code:
    handler_error

Message:
    Safe generic task execution failure message.

Category:
    HandlerExecution

Stage:
    HandlerExecution

Recoverability:
    Unknown

Operational diagnostics may include:

- Execution identity.
- Relevant task or artifact identity.
- Safe error code.
- Exception type.
- Failure category.
- Failure stage.

Use existing fallback tracing and lost-diagnostic accounting where
appropriate.

Do not add unrestricted verbose diagnostic logging.

Registered handlers remain trusted application code.

Document that handler-supplied failure messages must be safe for
eventual external consumption.

Do not claim automatic redaction can detect every possible secret
inside arbitrary handler-provided strings.

============================================================
10. FAILURE CAPTURE AND PRECEDENCE
============================================================

Capture failures at meaningful existing runtime boundaries:

- Submission.
- Admission.
- Scheduling.
- Input resolution.
- Handler resolution.
- Handler execution.
- Handler scope cleanup.
- Output validation.
- Output publication.
- Execution finalization.
- Retention cleanup.

Use Result<T> for expected failures where already appropriate.

Do not use exceptions for ordinary missing inputs or expected
validation outcomes.

Unexpected exceptions must be captured at the nearest meaningful
execution boundary.

Avoid logging the same exception independently at every layer.

Apply these primary failure rules:

Input resolution fails:
    Input resolution failure is primary.

Handler resolution fails:
    Handler resolution failure is primary.

Handler fails and scope disposal fails:
    Handler failure is primary.
    Disposal failure becomes related.

Handler succeeds and scope disposal fails:
    Disposal failure is primary.

Handler succeeds, cleanup succeeds, output is invalid:
    Output validation failure is primary.

Artifact publication fails before task success:
    Publication failure is primary unless an earlier meaningful
    task failure already exists.

Ordinary failure while cancellation is requested:
    Preserve existing failure-over-cancellation precedence.

Requested cancellation without actual failure:
    Preserve cancellation lifecycle semantics.

Unrequested OperationCanceledException:
    Treat as execution failure.

Post-publication cleanup failure:
    Record operational diagnostics.
    Do not modify the published terminal result.

Preserve the first meaningful task failure.

Capture additional failures before terminal publication as bounded
related diagnostics.

Do not execute the handler again because of recoverability metadata.

============================================================
11. CLEANUP BOUNDARIES
============================================================

Distinguish publication-critical cleanup from post-publication
cleanup.

Publication-critical cleanup includes:

- Handler scope disposal.
- Required task-scoped artifact stream disposal.
- Required artifact publication operations.

If publication-critical cleanup fails:

- The task cannot publish successful outputs.
- Preserve an earlier primary failure if present.
- Otherwise use the cleanup or publication failure as primary.
- Capture applicable secondary diagnostics.

Post-publication cleanup includes:

- Removing unused artifacts after successful publication.
- Retention expiry.
- Deleting completed execution artifacts.

If post-publication cleanup fails:

- Preserve the authoritative terminal task and workflow state.
- Record operational diagnostics.
- Preserve storage quota accounting.
- Preserve cleanup retry tracking.

Never mutate terminal snapshots to append failures discovered
after their publication.

============================================================
12. STEP 2.6.3 — FAILURE PROPAGATION
============================================================

Preserve independent branch execution.

Do not implement global fail-fast behaviour.

Preserve the existing incremental dependency scheduler.

Preserve allSucceeded:

- Wait until every direct predecessor is terminal.
- A task becomes eligible only if all direct predecessors succeeded.
- Otherwise mark the task Blocked.

Preserve allCompleted:

- Wait until every direct predecessor is terminal.
- Permit preparation regardless of predecessor success.
- Mandatory input bindings must still resolve successfully.
- Existing execution-wide cancellation can prevent dispatch.

Do not introduce new trigger rules.

Do not dynamically modify the dependency graph.

============================================================
13. BLOCKED TASK DIAGNOSTICS
============================================================

Enhance dependency failure diagnostics.

A blocked task must describe its direct unsuccessful predecessors.

Required information:

- Predecessor task ID.
- Predecessor terminal status.
- Total unsuccessful predecessor count.
- Whether the retained predecessor detail collection was truncated.

Use ordinal task identity ordering.

Retain details up to MaxDependencyFailureDetails.

Preserve the complete unsuccessful predecessor count even when
details are truncated.

Do not embed the predecessor's complete ExecutionFailure object.

Do not copy transitive root failure trees into blocked descendants.

Example:

A fails.
B depends on A and becomes blocked.
C depends on B and becomes blocked.

B records:
    predecessor A, Failed.

C records:
    predecessor B, Blocked.

C does not recursively copy A's complete failure.

Blocked tasks create zero attempts.

Do not represent blocked tasks as independently failed handlers.

Preserve the dependency_failed code.

Maintain the scheduler's incremental propagation complexity.

Do not introduce repeated whole-graph traversals to construct
dependency diagnostics.

Store bounded information during dependency processing or derive
it from the direct predecessor set at trigger evaluation.

============================================================
14. WORKFLOW PRIMARY FAILURE
============================================================

The first ordinary task failure observed and accepted by the
coordinator becomes the primary workflow failure.

Preserve its source task identity using the existing execution
information or explicit lightweight failure provenance.

Subsequent ordinary task failures:

- Remain authoritative in their own task snapshots.
- Do not replace the primary workflow failure.
- Are not copied into a large workflow-level failure tree.

Do not select a primary failure by alphabetical task ID when
that differs from observed execution order.

The deterministic guarantee applies to the observed sequence of
execution events.

Do not promise identical failure ordering across future parallel
executions.

============================================================
15. EXECUTION INVARIANT PRECEDENCE
============================================================

When a workflow-specific engine invariant violation prevents
safe orchestration from continuing:

- Use execution_invariant as the primary workflow-level failure.
- Preserve the previously selected ordinary workflow failure as
  a bounded related diagnostic.
- Preserve all existing terminal task states.
- Preserve their authoritative task failures.
- Preserve successful published outputs and artifacts.
- Stop advancing the affected workflow.
- Finalize unfinished work through existing safe lifecycle rules.

Do not rewrite previously published task failure classifications.

If no consistent terminal workflow snapshot can be produced,
retain the existing execution_finalization_failed completion-handle
fault mechanism.

============================================================
16. WORKFLOW OUTCOME AND SUMMARY
============================================================

Preserve existing terminal workflow states:

- Succeeded
- Failed
- Cancelled

Do not introduce PartiallySucceeded or CompletedWithErrors.

Rules:

All tasks succeed:
    Workflow succeeds.

One or more ordinary task failures:
    Workflow fails.

Independent successful branches after another branch fails:
    Workflow still fails.

Requested cancellation without an existing failure:
    Workflow follows existing Cancelled semantics.

Failure while cancellation is requested:
    Failure takes precedence.

Engine invariant violation:
    Workflow fails if consistent finalization is possible.

Finalization impossible:
    Completion handle faults.

Introduce a derived execution summary if needed to expose counts
for existing task states.

Include counts for:

- Total tasks.
- Pending.
- Ready.
- Running.
- Succeeded.
- Failed.
- Blocked.
- Cancelled.

Derive counts from authoritative immutable task snapshots.

Do not maintain another independently mutable counter model.

Adapt summary shape to actual existing domain state enum members.

============================================================
17. BATCH A ACCEPTANCE TESTS
============================================================

Add or extend tests covering:

Failure classification:

- Built-in error code mappings.
- Ordinal code lookup.
- Category and stage independence.
- Unknown custom handler code.
- Explicit handler recoverability.
- Invalid classification rejection.
- Reserved code cannot trigger engine-level control flow.
- Backward-compatible handler APIs.
- Transient errors do not schedule retries.

Diagnostic contracts:

- Defensive collection copying.
- Immutable failure snapshots.
- Related failure capture order.
- Related failure truncation.
- Validation error truncation.
- Diagnostic code length limits.
- Diagnostic message length limits.
- Safe handling of supplementary Unicode characters.
- Safe handling of invalid handler failure descriptors.
- No recursively embedded failure trees.
- Sensitive exception information excluded.

Failure precedence:

- Handler failure.
- Handler failure followed by disposal failure.
- Handler success followed by disposal failure.
- Output validation failure.
- Artifact commit failure.
- Related cleanup failures preserve primary cause.
- Post-publication diagnostics do not mutate terminal states.

Dependency propagation:

- Independent branch continuation.
- Multiple unsuccessful direct predecessors.
- Complete predecessor count with truncated details.
- Ordinal predecessor diagnostic ordering.
- Wait until all direct predecessors are terminal.
- Blocked descendants contain direct causes.
- No attempts for blocked tasks.
- allCompleted without data dependency.
- allCompleted with unavailable producer output.
- Successful producer with missing named output.
- Published null remains a successfully resolved value.

Workflow outcomes:

- Multiple independently failed tasks.
- First observed ordinary failure remains primary.
- Later invariant failure takes workflow-level precedence.
- Existing task failure information preserved.
- Derived execution summary counts are accurate.
- Successful outputs preserved after unrelated failures.

Run:

dotnet build FlowEngine.sln -c Release --no-restore
dotnet test FlowEngine.sln -c Release --no-build
dotnet format FlowEngine.sln --verify-no-changes --no-restore

Resolve issues before proceeding to Batch B.

Record a concise Batch A implementation history entry.

============================================================
BATCH B — INFRASTRUCTURE AND RECOVERY BOUNDARIES
============================================================

============================================================
18. STEP 2.6.5 — FAILURE ISOLATION
============================================================

Contain failures at the smallest boundary that can safely handle
them.

Task boundary:

- Handler failures.
- Input resolution failures.
- Output validation failures.
- Recoverable storage failures.
- Task-local cleanup failures.

Fail the affected task.
Allow unrelated eligible workflow tasks to continue.

Workflow boundary:

- Scheduler inconsistency.
- Invalid execution state transition.
- Workflow-local orchestration invariant failure.

Stop the affected workflow.
Preserve other workflows and healthy shared execution infrastructure.

Worker boundary:

- Unexpected worker-loop failure that escapes normal per-workflow
  containment.

Observe the fault.
Escalate to manager-level fault handling.

Manager boundary:

- Shared active execution registry inconsistency.
- Lost shared execution ownership.
- Inability to maintain admission or worker-pool guarantees.

Stop accepting new executions.
Initiate controlled shutdown of owned work.

Host startup boundary:

- Artifact provider initialization failure.
- Invalid startup configuration.
- Failure to establish required storage root ownership.

Fail startup using existing application startup conventions.

Do not attempt to continue with unsafe required infrastructure.

============================================================
19. SAFE WORKFLOW ABNORMAL FINALIZATION
============================================================

When a workflow-local invariant prevents further execution:

- Stop dispatching new tasks.
- Preserve all existing terminal task states.
- Preserve previously published successful outputs.
- Preserve published artifacts under appropriate lifecycle rules.
- Fail unfinished running attempts.
- Cancel unfinished pending or ready tasks according to existing
  abnormal finalization semantics.
- Discard unpublished outputs.
- Clean uncommitted staged artifacts.
- Dispose or safely settle handler resources.
- Record execution-level failure diagnostics.
- Publish a consistent terminal Failed workflow when possible.

If consistent finalization is impossible:

- Fault the completion handle explicitly.
- Preserve the last consistent snapshot.
- Record a safe operational diagnostic.
- Settle execution resource ownership.

Do not leave accepted execution handles pending indefinitely due
to an internal failure when the manager can safely settle them.

Do not manufacture successful task outcomes.

============================================================
20. WORKER REUSE
============================================================

Preserve the existing fixed-size worker pool.

A safely contained task or workflow failure must not permanently
remove a worker.

A worker returns to queue processing after:

- Its owned execution has been finalized or safely faulted.
- Active registry ownership has been settled.
- Handler resources have been disposed.
- Cancellation callbacks have been observed.
- Execution-only resources have been released.
- Artifact lifecycle responsibilities have been transferred or settled.

Do not restart an already completed workflow.

Do not automatically retry failed tasks.

Do not implement automatic worker replacement.

Do not add dynamic worker scaling or a distributed supervisor.

============================================================
21. UNEXPECTED WORKER-LOOP FAULT
============================================================

Inspect the existing worker pool orchestration.

Ensure a fault escaping a worker's normal execution containment
boundary is observed promptly.

Do not rely on waiting for all remaining long-lived workers to
finish before noticing an individual unexpected worker fault.

For the first unexpected worker-loop fault:

1. Capture the original safe manager-level diagnostic.
2. Atomically transition the manager into faulted/unavailable state.
3. Reject further submissions.
4. Initiate controlled settlement of queued executions.
5. Signal cancellation or shutdown to active executions.
6. Preserve existing failure-over-cancellation precedence.
7. Observe worker completion and cleanup.
8. Settle accepted execution handles wherever safely possible.
9. Release shared infrastructure only after owned operations stop.

Preserve the first fatal manager diagnostic.

Later fatal diagnostics must not replace the original cause.

Manager fault handling must be idempotent.

Concurrent shutdown and manager fault requests must converge on
one controlled lifecycle transition.

Do not implement a second competing shutdown path.

Important concurrency requirements:

- A faulting worker must not await the completion of the entire
  worker pool from inside its own execution path.
- Do not await asynchronous operations while holding the manager's
  admission/cancellation/publication lock.
- Do not perform blocking filesystem cleanup while holding that
  global lock.
- Avoid shutdown task cycles and self-await deadlocks.
- Do not dispose shared artifact storage while workers still own
  active storage operations.

Reuse existing shutdown structures and lifecycle ownership.

The new internal availability mechanism does not require a public
manager lifecycle API.

Preserve the existing unavailable submission error contract.

Ordinary failed workflows must not transition the manager into
faulted state.

============================================================
22. ACCEPTED EXECUTION OWNERSHIP
============================================================

Every accepted execution must have a clearly defined owner until a
terminal result or completion fault is published.

Preserve existing queued and active registries.

Do not silently lose an accepted execution during:

- Queue removal.
- Transition from pending to active.
- Workflow finalization.
- Worker fault.
- Manager shutdown.

An ownership inconsistency affecting the shared registry must be
treated as a manager-level invariant failure.

Use existing ownership information to settle affected handles.

If an execution cannot be safely finalized, fault its completion
handle rather than inventing a terminal state.

Do not introduce durable execution recovery or persistent ownership
tracking during this task.

============================================================
23. ARTIFACT AND CLEANUP RECOVERY
============================================================

Preserve Step 2.5 artifact guarantees.

Ensure the new failure handling model does not alter:

- Execution-scoped authorization.
- Artifact reference provenance.
- Staged publication.
- Atomic engine-level output visibility.
- Immutable published artifacts.
- Quota reservation and accounting.
- Pending-deletion tracking.
- Retention rules.
- External resource ownership.

Expected provider failures remain ordinary structured storage
failures.

Unexpected provider exceptions must be captured at an appropriate
storage, task or execution boundary.

Actual shared infrastructure invariants escalate appropriately.

When cleanup fails:

- Preserve the original primary failure.
- Attach bounded related diagnostics when terminal publication has
  not yet occurred and the failure is relevant.
- Record operational diagnostics after terminal publication.
- Preserve resource ownership and retry tracking.
- Do not release byte accounting prematurely.
- Do not mutate terminal execution state.

Keep the existing bounded artifact cleanup retry mechanism.

Do not redesign storage retention or implement the complete
execution history repository yet.

============================================================
24. DIAGNOSTIC FAILURE CONTAINMENT
============================================================

Preserve the existing best-effort diagnostic reporting path.

A logger exception must not:

- Replace a task's primary failure.
- Change workflow outcome.
- Prevent handler disposal.
- Prevent artifact cleanup.
- Prevent worker reuse.
- Prevent manager shutdown.
- Cause an unobserved background task failure.

Retain existing fallback tracing and lost-diagnostic accounting.

Use the existing structured logging infrastructure.

Do not introduce a new logging backend.

============================================================
25. BATCH B ACCEPTANCE TESTS
============================================================

Add or extend deterministic tests covering:

Workflow-local recovery:

- Unexpected handler exception.
- Unexpected input resolution exception.
- Handler construction failure.
- Workflow-local scheduling invariant.
- Invalid state transition handling.
- Safe abnormal finalization.
- Previously successful tasks remain unchanged.
- Running unfinished attempts become failed.
- Untouched tasks are settled correctly.
- Completion-handle finalization fault.
- Last consistent snapshot preserved.
- Subsequent execution succeeds using the same worker.

Manager-level recovery:

- Unexpected worker-loop failure is promptly observed.
- Shared registry inconsistency escalates appropriately.
- Manager rejects submissions after fatal fault.
- Original fatal manager diagnostic is preserved.
- Queued execution handles are settled.
- Active executions receive controlled shutdown.
- Manager fault and explicit shutdown do not deadlock.
- Faulting worker does not wait on its own completion.
- Shared storage is not disposed while active operations remain.
- Normal task failure does not stop the manager.
- Normal workflow failure does not stop the manager.

Artifact regression:

- Staged artifact cleanup on failure.
- Artifact publication failure.
- Multi-artifact partial commit compensation.
- Successful upstream artifact preservation.
- Provider exception containment.
- Cleanup failure preserves primary task failure.
- Post-publication cleanup does not mutate task success.
- Failed deletion remains accounted against storage quotas.
- Existing artifact authorization remains valid.

Cancellation regression:

- Cancellation before handler invocation.
- Requested cancellation during handler execution.
- Unrequested cancellation exception.
- Failure followed by cancellation.
- Failure returned during cancellation.
- Existing late successful result publication semantics.
- Handler cleanup failure during cancellation.
- Cancellation callback exception handling.

Diagnostic regression:

- Safe exception information.
- Logger failure.
- Fallback diagnostic behaviour.
- Related failure limits.
- No terminal snapshot mutation.
- No unobserved owned background task failures.

Large graph regression:

- Deep failure propagation chain.
- Failure fan-out to many blocked successors.
- Multiple failed prerequisite joins.
- Bounded dependency diagnostics.
- Correct terminal task counts.
- No repeated full graph traversal introduced.

Use existing test infrastructure.

Prefer extending tests that already cover these behaviours over
duplicating equivalent scenarios.

============================================================
26. DETERMINISTIC TESTING REQUIREMENTS
============================================================

Use:

- TaskCompletionSource.
- Explicit synchronization barriers.
- Controlled streams.
- Fake or controlled TimeProvider.
- Existing dependency injection test doubles.
- Isolated temporary artifact storage directories.

Do not use arbitrary Task.Delay operations to establish
concurrency ordering.

Bounded timeouts may be used as test watchdogs.

Do not require real external databases or network services.

Do not create production failure injection endpoints.

Do not add unnecessary production abstractions solely for testing.

Use focused internal test hooks only when compatible with the
existing project structure.

Do not delete or weaken existing tests to achieve a passing build.

Update existing expectations only where their behaviour explicitly
changes through this approved specification.

============================================================
27. DOCUMENTATION MAINTENANCE
============================================================

Follow the newly established authoritative documentation structure.

After each meaningful batch:

- Record a concise entry in docs/history/phase-02.md.
- Keep docs/STATUS.md accurate.

After the full implementation:

- Mark Step 2.6 complete only if verified.
- Set the next action to Step 2.7 — Cancellation Refinement.
- Record actual final test counts and verification results.

Update relevant architecture documents:

docs/architecture/execution-engine.md

Describe:

- Failure classification.
- Primary and related failures.
- Dependency diagnostics.
- Workflow failure precedence.
- Worker recovery.
- Manager fault boundaries.

docs/architecture/runtime-data-flow.md

Update only the relevant runtime failure diagnostic contracts.

docs/architecture/artifact-system.md

Update only if artifact failure handling or cleanup responsibilities
materially changed.

Add a focused ADR using the next available number for:

Structured execution failures and failure isolation boundaries.

Preserve previous ADR numbering and historical decisions.

Update docs/CHANGELOG.md under Unreleased for relevant implemented
capabilities.

Do not create new standalone progress files.

Do not duplicate the current progress table in architecture or
specification documents.

Do not rewrite historical implementation records.

Do not modify AGENTS.md unless a genuine documentation or coding
workflow change is required.

Preserve v0.1.0 as the latest released version.

Phase 2 and v0.2.0 remain in development.

============================================================
28. EXPLICITLY OUT OF SCOPE
============================================================

Do not implement:

- Automatic task retries.
- Preparation retries.
- Retry delays or exponential backoff.
- Retry configuration.
- Idempotency key generation.
- Task capability declarations for retry safety.
- New retry scheduler states.
- Parallel task execution.
- Automatic worker replacement.
- Dynamic worker scaling.
- Distributed workers.
- Durable execution recovery.
- Execution replay.
- Database persistence.
- Complete execution history repository.
- Execution REST endpoints.
- Artifact HTTP endpoints.
- Production built-in handlers.
- Health-check HTTP endpoints.
- New logging infrastructure.
- Configurable global fail-fast policies.
- New task trigger types.
- PartialSuccess workflow state.
- Root-cause traversal query API.
- Frontend development.
- Release preparation.
- GitHub settings changes.
- Unrelated package upgrades.

Do not add inactive configuration options for these future features.

Do not add speculative placeholder implementations.

Do not begin Step 2.7.

============================================================
29. CODE QUALITY REQUIREMENTS
============================================================

Follow existing repository conventions.

Maintain:

- Immutable domain values.
- Strong state invariants.
- Nullable reference type correctness.
- Explicit ownership boundaries.
- Deterministic ordering.
- Result-based expected error handling.
- Cancellation-aware asynchronous operations.
- Bounded diagnostic collections.
- Safe resource disposal.
- Cohesive classes and appropriate project boundaries.

Avoid:

- Duplicate authoritative failure state.
- Recursive failure diagnostic trees.
- Unbounded exception collection retention.
- Repeated complete DAG traversal on failures.
- Unnecessary global locks.
- Exceptions for ordinary expected failures.
- Unobserved asynchronous operations.
- Fire-and-forget shutdown paths.
- Sync-over-async.
- Broad unrelated refactoring.
- New dependencies without a concrete requirement.

Preserve the incremental scheduler's approximate complexity:

O(E + V log V)

Exclude JSON payload processing, snapshot construction and handler
execution from this algorithmic complexity claim.

Failure diagnostic details must remain bounded.

Do not independently redesign the existing lifecycle model.

Where illustrative signatures differ from the actual repository,
adapt signatures to existing conventions while preserving all
approved behavioural requirements.

Document material adaptations.

============================================================
30. FINAL VERIFICATION
============================================================

Run:

dotnet restore FlowEngine.sln

dotnet build FlowEngine.sln -c Release --no-restore

dotnet test FlowEngine.sln -c Release --no-build

dotnet format FlowEngine.sln --verify-no-changes --no-restore

git diff --check

git status --short

Inspect the actual final diff and relevant untracked files.

Verify:

- Existing relevant tests continue to pass.
- All newly added tests pass.
- No unexpected test skips.
- No compilation errors.
- No new build warnings.
- Formatting passes.
- No sensitive exception information is exposed.
- No accidental artifact ownership changes.
- No unintended workflow JSON contract changes.
- No new automatic retry behaviour.
- No unintended cancellation policy changes.
- No leaked execution ownership.
- No background worker fault left unobserved.
- No duplicated progress documents.
- No unrelated package or project changes.

Perform an implementation self-review focused on:

1. Primary failure precedence.
2. Related failure collection limits.
3. Classification and stage correctness.
4. Recoverability independence from retries.
5. Immutable terminal snapshots.
6. Direct predecessor diagnostics.
7. Deterministic failure ordering.
8. Scheduler consistency.
9. Worker-loop fault observation.
10. Manager fault versus shutdown races.
11. Execution handle completion guarantees.
12. Handler disposal and artifact cleanup.
13. Safe exception handling.
14. Preservation of Step 2.5 artifact guarantees.
15. Documentation single-source-of-truth requirements.

Fix discovered issues and rerun affected verification commands.

============================================================
31. FINAL RESPONSE
============================================================

Provide:

1. Implementation summary.

2. Completion status for:
   - 2.6.1
   - 2.6.2
   - 2.6.3
   - 2.6.4
   - 2.6.5
   - 2.6.6

3. Batch A and Batch B completion status.

4. New and modified files grouped by project.

5. Final failure model and its compatibility with existing code.

6. Failure category, stage and recoverability mapping details.

7. Primary and related failure behaviour.

8. Dependency propagation and manager recovery behaviour.

9. Configuration options introduced.

10. Baseline versus final test results:
    - Unit tests.
    - Integration tests.
    - Total tests.
    - Failures.
    - Skips.
    - Warnings.
    - Errors.

11. Actual verification commands and results.

12. Known limitations and unresolved issues.

13. Documentation updates and authoritative current status location.

14. Material implementation adaptations or deviations from illustrative
    signatures.

15. Remaining work deferred to future phases.

16. Exact next planned step:
    Step 2.7 — Cancellation Refinement.

17. Suggested conventional commit message.

18. Suggested pull request title and description.

Do not commit, push or merge changes.

Do not claim verification passed unless it was actually executed.

Do not mark Step 2.6 complete if required functionality,
regression tests or acceptance criteria remain unfinished.

Begin implementation now.