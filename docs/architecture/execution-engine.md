# Phase 2 execution engine

Steps 2.1 through 2.4 are the first internal milestone toward v0.2.0. See [ADR 0005](../decisions/0005-in-memory-execution.md) and the [architecture](../architecture/overview.md).

## Submit and observe

Register handlers with AddFlowEngineTasks during service composition. For example, a host with a custom ITaskHandler implementation can call `services.AddFlowEngineTasks(tasks => tasks.Register<MyTaskHandler>("custom.task"))`. The shipped host registers none. Unknown types remain valid for planning and fail preparation during execution.

After host startup, call IExecutionManager.Submit with a WorkflowDefinition. Check IsSuccess before reading Value. Planning errors, queue_full and unavailable reject submission. The submission token ends at acceptance. Retain the handle to read Snapshot or await Completion. Cancel takes the execution UUID. A queued cancellation completes immediately without starting the workflow. Active cancellation signals the handler and waits for scope disposal. Failure wins if the handler returns a failure while cancelling.

The Execution configuration section defaults to MaxConcurrentWorkflows of 3 and MaxQueuedWorkflows of 100. Both must be positive. Shutdown rejects submissions, cancels queued and active work and awaits workers within the host shutdown budget.

## Dispatch and completion

Roots enter an ordinal priority queue. Each terminal event visits direct successors once. A remaining count and an unsuccessful flag suffice for both triggers. A failed parent leaves a join pending until its last parent finishes. Then allSucceeded blocks the join and allCompleted permits preparation. Blocked events propagate iteratively. Scheduling takes O(E + V log V) time and O(V + E) space excluding payloads and snapshots.

Each dispatched task gets one UUIDv7 attempt numbered 1. Literal, parameter and task-output inputs resolve before dispatch. Missing values fail preparation even for allCompleted. [Runtime data flow](runtime-data-flow.md) describes the request overload, budgets and artifact capabilities. Typed handlers validate configuration inside the attempt. Handler authors must return safe messages. Unexpected exceptions log the execution ID and exception type only.

Completion requires terminal tasks and no active handler. An exhausted queue with unfinished tasks yields execution_invariant. Independent branches continue after failure. Results live only as long as callers retain them. Completed artifacts have a separate temporary retention policy. Execution history and production handlers remain deferred.

## State and publication rules

Each run starts Pending. A worker starts it as Running or cancellation completes it without starting. Running can succeed, fail or enter Cancelling. Cancelling ends in Failed or Cancelled. Completed workflows reject further cancellation.

A pending task becomes Ready, Blocked or Cancelled. A ready task may fail preparation or cancel without an attempt. Dispatch starts one Running attempt. Its terminal status and timestamp match the task. A failed or blocked task carries a diagnostic. Successful outputs are copied on storage and read. Publication checks child ownership, timestamps, terminal states and outcome consistency.

Admission, cancellation routing and final publication share a lock. Queued cancellation removes the entry. Active cancellation signals the coordinator once. Preparation checks the token before and after input and handler resolution. A late success remains successful on the task. If cancellation wins the publication lock, the workflow cancels unless a failure exists. A cancellation exception without a requested token counts as a failure.

A keyed handler lease owns its async scope. Failed construction disposes partial dependencies. Cleanup precedes terminal task publication. A disposal exception produces cleanup_error unless an earlier failure already exists. Missing results produce invalid_result. Orchestration errors produce execution_invariant. Unfinished running attempts fail and untouched tasks cancel. A worker faults Completion with execution_finalization_failed if it cannot publish a consistent snapshot. Callers should await Completion and handle this exception.

The worker observes cancellation callback errors before disposing the cancellation source. Diagnostic failures fall back to trace and a lost diagnostic counter. A missing active registration closes admission and starts controlled shutdown. A noncooperative handler or callback can delay shutdown.

## Structured failures

[ADR 0009](../decisions/0009-failure-isolation.md) defines the isolation boundaries. ExecutionFailure combines a stable code and safe message with an ordinal catalogue category, the actual stage and diagnostic recoverability. For example, a storage quota failure during a handler call is ResourceLimit at HandlerExecution. A commit failure is Infrastructure at OutputPublication. Invalid configuration in a typed handler is Configuration at HandlerExecution.

TaskExecutionResult.Fail(code, message) treats a handler code as HandlerExecution with Unknown recoverability, including codes that coincide with engine invariants. The overload accepts Configuration, HandlerExecution, OutputValidation, ResourceLimit, Infrastructure or Unknown and a defined recoverability. The coordinator controls the stage. Handlers must supply safe messages. No filter can reliably identify every secret. Unexpected exceptions contribute only generic messages and safe operational context.

The first task failure retains precedence over cleanup. Reader and scope disposal must succeed before publication. Later critical failures become flat RelatedFailures in capture order. The first observed failed task supplies the workflow failure and SourceTaskId. Other failures remain on their tasks. A workflow invariant takes precedence, retaining the earlier primary as a related diagnostic. Summary counts are derived from the immutable task map.

Blocked tasks have no attempt. At trigger evaluation the coordinator reads the planner's ordinal direct predecessor list once, retaining unsuccessful IDs and terminal states plus their full count. DependenciesTruncated signals omitted details. Descendants reference their own immediate parents only.

The Execution section requires positive MaxRelatedFailures (16), MaxFailureCodeLength (128), MaxFailureMessageLength (2048) and MaxDependencyFailureDetails (100). Lengths count UTF-16 units. Invalid or oversized handler codes produce invalid_result. Message clipping respects surrogate pairs. RelatedFailuresTruncated signals actual overflow.

Unknown means insufficient evidence. Transient conditions may resolve, Permanent failures are unlikely to succeed unchanged and RequiresIntervention needs a change to configuration, resources or external state. Recoverability says nothing about task retry safety. Safety and retry policy are separate decisions. Execution still allows one attempt. Future retry design must define idempotency and preserve upstream output isolation. Attempt IDs cannot serve as stable logical operation keys.

## Worker and manager recovery

A worker settles each run, observes cancellation callbacks and releases resources before accepting another. A local invariant stops dispatch for that workflow and retains the active stage, including scheduling or output publication. An undetermined boundary uses Unknown. Existing terminal tasks and published outputs survive. An impossible finalization faults the handle while leaving its last consistent snapshot readable.

Each worker loop has an observer. An escaping failure or shared registry inconsistency records the first fatal diagnostic, closes admission with unavailable, settles queued runs and requests active cancellation. Explicit shutdown uses the same transition. Only the supervisor joins the pool and releases shared storage after workers and cleanup stop. Workers never join themselves. Required storage initialization failures abort startup.

## Verification

ExecutionLifecycleTests exercises cancellation boundaries, disposal, callback exceptions, logger failures, clock faults and reuse of a single worker. SchedulerTests exercises malformed plan views, duplicate and early events, joins and deep blocking. The scheduler validates adjacency and edge consistency once using temporary sets, then updates only direct successors.
