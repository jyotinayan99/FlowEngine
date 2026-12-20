# FlowEngine agent guide

Start here when resuming work in this checkout. Read the current user request, then check `git status --short`, `git diff`, `git diff --cached` and `git log -5 --oneline`. Inspect relevant untracked files too. Preserve existing edits.

## Find the context

| Question | Where to look |
| --- | --- |
| What ships today? | [Project overview](README.md), [local setup](docs/getting-started.md) and [workflow contract](docs/workflows.md) |
| What was planned? | Phase 1 specification (local AGENTS/phase-01-specification.md). Sections 46–48 cover tests and performance, 50–52 cover implementation batches and completion criteria. |
| What has already been tried? | Implementation history (local docs/implementation/phase-01-progress.md). Read the latest handoff first, then relevant historical attempts. Check Git history for the actual changes. |
| Why was it designed this way? | [Architecture](docs/architecture/overview.md) and the decision records linked there |
| What might come next? | [Roadmap](docs/roadmap/README.md) and design notes (local docs/design/README.md). See the [Phase 2 specification](AGENTS/phase-02-specification.md) and [active handoff](docs/implementation/phase-02-progress.md) for Steps 2.1 through 2.4 and [Step 2.5](AGENTS/phase-02-step-05-specification.md). |
| How can I reproduce behavior? | [HTTP requests](examples/FlowEngine.http), [schema](docs/schemas/workflow.v1.schema.json), unit tests and integration tests |

## Current baseline

Phase 2A adds internal execution. Phase 2B adds [runtime data flow and temporary artifacts](docs/design/runtime-data-flow.md). Use isolated artifact roots in tests. Read the Phase 2 handoff first. The Phase 1 HTTP boundary remains unchanged.

Phase 1 implements stateless validation and deterministic planning on .NET 10. The v1 endpoints accept JSON definitions. They do not execute tasks or persist anything. The original Batch 0 stop instruction applied to the initial implementation. Do not restart completed batches.

Trace requests from WorkflowsController through WorkflowDefinitionMapper and IWorkflowPlanner to DagWorkflowPlanner. Keep contract types independent of domain models. Preserve Newtonsoft.Json strict input rules, defensive JToken copies, ordinal graph ordering, cancellation and structured errors. Stages visualize dependencies. They do not define runtime barriers.

## Continue work

- Use the current request to select scope. Verify past claims against code and tests. If asked to resume without a task, look for an explicitly unfinished item in the latest handoff. If none exists, summarize the state and ask which outcome to pursue.
- Follow the [build and test guide](docs/getting-started.md) and [CI workflow](.github/workflows/ci.yml). Build before using `--no-build`. Report failures, skipped checks and the actual results. For documentation changes, verify relative links and examples.
- Keep public documentation consistent with the API. Keep Phase 1 history local. Track the Phase 2 specification and progress file. Do not commit, push or deploy unless requested.
- After meaningful work, add a dated entry under Latest handoff in the active phase progress file, newest first. Record the task, starting revision, changes, failed approaches and causes, commands and outcomes, remaining blockers and next action. Never record credentials or request payloads containing secrets.
- When a new phase is agreed, create its specification under `AGENTS/` and its attempt log under `docs/implementation/`. Update this index to point to both.

## Reusable prompt

> Read AGENTS.md, the latest handoff and the relevant plan sections. Check the working tree and current implementation before changing anything. Continue the requested task from the last verified state, run the relevant checks, and update the local handoff. My task is …
