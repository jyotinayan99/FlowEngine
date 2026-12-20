# FlowEngine agent guide

## Before implementing

1. Read this guide and [current status](docs/STATUS.md).
2. Read the relevant approved [phase specification](docs/specifications/phase-02/specification.md), substantial step requirements and [architecture](docs/architecture/overview.md). Consult the [documentation index](docs/README.md) and [phase history](docs/history/phase-02.md) for context.
3. Run `git status --short`, `git diff`, `git diff --cached` and `git log -5 --oneline`. Inspect relevant untracked files, code and tests. Preserve existing edits.
4. Verify scope against the request. Historical batch instructions apply to their original work. If scope is unclear, ask before starting new functionality.

## Boundaries

Keep HTTP contracts independent of domain models. Preserve strict Newtonsoft.Json parsing, defensive token copies, ordinal graph ordering, structured diagnostics and cooperative cancellation. Stages visualize dependencies. Keep coordinator-owned publication, scoped handlers and isolated test storage. Never record credentials or sensitive payloads. Do not commit, push or deploy unless requested.

## Verification

Follow the [setup guide](docs/guides/getting-started.md) and [CI workflow](.github/workflows/ci.yml). Build successfully before using --no-build.

```sh
dotnet restore FlowEngine.sln
dotnet build FlowEngine.sln -c Release --no-restore
dotnet test FlowEngine.sln -c Release --no-build
dotnet format FlowEngine.sln --verify-no-changes --no-restore
git diff --check
```

Check links and examples for documentation changes. Report actual failures and skipped checks.

## After implementing

1. Verify the change and update the single repository-wide STATUS.md with the resulting state.
2. Prepend a dated entry to the active phase history. Include starting revision, scope, files, problems, resolutions, commands, results, limitations and next action. Preserve older entries.
3. Update architecture only for changed behavior or boundaries. Organize by subsystem. Add an ADR only for a meaningful decision.
4. Update the single ROADMAP.md only for planning changes, CHANGELOG.md for user-facing changes and the root README only for material public description changes.
5. Preserve approved specifications. Record any discovered problem and required deviation explicitly in the specification, decision record and history.

Create one docs/specifications/phase-NN directory and one docs/history/phase-NN.md when a phase is agreed. Reserve separate specifications for substantial steps. Keep private Phase 1 material local. Avoid speculative files, per-step logs and duplicate summaries. Keep session history out of architecture and this guide.
