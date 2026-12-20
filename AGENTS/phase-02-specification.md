# Phase 2 specification

Phase 2A covers Steps 2.1 through 2.4. Preserve the v0.1.0 [planning contract](../docs/workflows.md), [original roadmap](../docs/roadmap/README.md) and modular boundaries. See the [runtime design](../docs/design/phase-02-execution-engine.md) and [handoff](../docs/implementation/phase-02-progress.md).

1. Model independent workflow, task and attempt snapshots with UUIDv7 identifiers, UTC TimeProvider timestamps and isolated JSON. Associate the immutable plan and definition in Engine.
2. Enforce terminal immutability. Pending workflows start or cancel. Running workflows succeed, fail or begin cancellation. Cancelling workflows cancel or fail. Pending tasks become ready, blocked or cancelled. Ready tasks start, fail preparation or cancel. Running tasks and their single attempts succeed, fail or cancel together.
3. Register explicit scoped handlers with optional typed Newtonsoft configuration. Return safe structured errors. Resolve literals before dispatch and reject unsupported bindings without attempts.
4. Bound FIFO admission and run one sequential coordinator per admitted workflow. Use incremental terminal propagation and ordinal ready selection. Wait for every predecessor. Respect both triggers, failure precedence, cancellation and orderly shutdown.

Acceptance requires Release build, both test projects and formatting per [CI](../.github/workflows/ci.yml). Exercise blocked chains, fan-in, isolation, queue pressure, exceptions and shutdown without sleeps. No execution routes, persistence, retries, parallel tasks or production handlers. The Step 2.5 specification below supersedes the literal-only limitation.

## Pre-merge acceptance

Preserve fixed workers, single-writer coordination and keyed DI. Serialize cancellation against publication. Observe callback and disposal errors and contain diagnostic failures. Publish one consistent result or fault the handle if finalization fails. Verify worker reuse after exceptions, malformed graph rejection, timestamp and identity checks and pre-dispatch cancellation. Validate the PR merge commit with SHA-256 aware checkout. Phase 2 and v0.2.0 remain open.

## Phase 2B

[Step 2.5 runtime data flow and managed artifacts](phase-02-step-05-specification.md) extends the original scope.
