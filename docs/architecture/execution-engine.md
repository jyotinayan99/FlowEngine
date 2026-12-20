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

The worker observes cancellation callback errors before disposing the cancellation source. Diagnostic failures fall back to trace and a lost diagnostic counter. An impossible missing active registration faults the worker because manager ownership has been violated. A noncooperative handler or callback can delay shutdown.

## Verification

ExecutionLifecycleTests exercises cancellation boundaries, disposal, callback exceptions, logger failures, clock faults and reuse of a single worker. SchedulerTests exercises malformed plan views, duplicate and early events, joins and deep blocking. The scheduler validates adjacency and edge consistency once using temporary sets, then updates only direct successors.
