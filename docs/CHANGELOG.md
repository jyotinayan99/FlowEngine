# Changelog

## Unreleased

- Execution snapshots expose classified failures, bounded cleanup and dependency diagnostics, and task counts. Fatal worker faults close admission and settle accepted work.

- In-process callers can submit and cancel workflows and observe immutable execution snapshots. Registered handlers run sequentially within a workflow.
- Tasks can consume typed parameters and named outputs or exchange streamed files through restricted artifact access.
- Hosts require exclusive access to a [dedicated local storage directory](guides/getting-started.md#local-artifact-storage). HTTP workflow routes still cover validation and planning only.

## v0.1.0

- Introduced versioned JSON workflow definitions with typed parameters, input bindings and structured validation errors.
- Added HTTP validation and deterministic DAG planning with inferred dependencies, cycle diagnostics and dependency stages.
