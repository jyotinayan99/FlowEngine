# Phase 2 implementation history

Entries are newest first. Earlier next actions describe the state at the time. See [current status](../STATUS.md).

### 2026-12-21 — Step 2.6 pre-merge hardening

Started from the uncommitted Step 2.6 tree at ebe8b94. Coordinator now rolls back before cancellation publication and tracks the active orchestration stage. AttemptArtifacts preserves failed-write cleanup diagnostics and respects pending deletion. Updated execution and artifact architecture and extended RecoveryTests, ExecutionTests and ExecutionLifecycleTests. Two write tests initially observed cancellation before it reached the linked token. Explicit synchronization fixed the test double. Release verification used dotnet restore FlowEngine.sln, dotnet build FlowEngine.sln -c Release --no-restore, dotnet test FlowEngine.sln -c Release --no-build and dotnet format FlowEngine.sln --verify-no-changes --no-restore. Passed 77 unit and 140 integration tests with no failures, skips, warnings or errors. Repeated 16 focused cases three times. git diff --check passed and git status --short was reviewed. Windows only, with simulated deletion faults over isolated real storage. Next planned work is Step 2.7 cancellation refinement.

### 2026-12-21 — Step 2.6 Batch B and final review

Started at ebe8b94 with Batch A in the working tree. ExecutionManager now observes individual worker faults and shares shutdown ownership. Coordinator, AttemptArtifacts, ArtifactRetention and HandlerRegistry contain provider and cleanup failures. Added deterministic recovery, large graph and failure ordering tests, updated architecture and recorded [ADR 0009](../decisions/0009-failure-isolation.md). Review found an ambiguous aggregate exception from handler construction. A dedicated exception now identifies actual construction and cleanup errors. Initial Batch B passed 77 unit and 130 integration tests. Final dotnet restore FlowEngine.sln, dotnet build FlowEngine.sln -c Release --no-restore, dotnet test FlowEngine.sln -c Release --no-build and dotnet format FlowEngine.sln --verify-no-changes --no-restore passed with 77 unit and 135 integration tests, zero failures, skips, warnings or errors. git diff --check passed and git status --short was reviewed. Local Windows verification only. Cooperative shutdown still depends on handlers and callbacks settling. Next is Step 2.7 cancellation refinement.

### 2026-12-21 — Step 2.6 Batch A

Started at ebe8b94 on main. Baseline restore, Release build, tests (71 unit and 118 integration) and format verification passed. Extended ExecutionFailure, Result, handler results and Coordinator with classification, bounded secondary diagnostics, dependency details and derived counts. The sandbox canceled compilation. Reran dotnet format FlowEngine.sln --no-restore, dotnet build FlowEngine.sln -c Release --no-restore, dotnet test FlowEngine.sln -c Release --no-build and dotnet format FlowEngine.sln --verify-no-changes --no-restore outside it. Passed 77 unit and 120 integration cases without skips, warnings or errors. Manager fault handling and cleanup remain for Batch B.

### 2026-12-21 — Documentation consolidation

Started at 378c1e1 on docs/restructure-project-documentation after Step 2.5 reached local main. Moved specifications, decisions, guides and history. Split architecture by responsibility and kept private files ignored. Corrected an overview extraction error using the original Git content. Restore, Release build, tests and format verification matched the Batch C baseline. No runtime changes. Next define Step 2.6 acceptance criteria.

### 2026-12-21 - Step 2.5 Batch C

Started at b661964 on feature/runtime-data-flow. Added ExecutionHandle to avoid retaining the coordinator through completed handles. ArtifactRetention tracks only completed ownership keys, orders equal timestamps by completion sequence and retries failed deletions on scheduled sweeps. Added controlled-time expiration, transformation, active isolation, cancellation, quota recovery and startup tests. Updated the [runtime guide](../architecture/runtime-data-flow.md), architecture, roadmap, setup, index and ADRs 0006 through 0008.

Review identified dictionary-order dependence in the partial commit test and possible loss of diagnostics when a failed write also fails cleanup. Commit now visits sorted UUIDs and failed staging checks pending deletion. IsolatedFactory uses host settings so tests exercise configuration binding. Initial Batch C checks passed 69 unit and 109 integration cases. Further checks passed 71 and 112. Final dotnet restore FlowEngine.sln, dotnet build FlowEngine.sln -c Release --no-restore, dotnet test FlowEngine.sln -c Release --no-build and dotnet format FlowEngine.sln --verify-no-changes --no-restore passed with 71 unit and 118 integration cases, no failures, skips, warnings or errors. git diff --check passed. Reviewed git status --short, untracked files, local links and example tests. No release or hosted CI actions. Storage is ephemeral and requires a private local root. No known blockers. Next is Phase 2B Step 2.6 failure handling refinement.

### 2026-12-21 - Step 2.5 Batch B

Started at b661964 on feature/runtime-data-flow. Added ArtifactReference, ITaskArtifacts, AttemptArtifacts and FileSystemArtifactStore. The ownership marker doubles as an exclusive lock. Flat UUID pairs remove the need for task path segments. Storage charges active writes through successful deletion. Attempt cleanup closes readers and retains staged ownership through scope disposal. Tested partial commit compensation, link rejection and isolated hosting. No build or test regressions. Ran the Batch A format, Release build, test and formatting verification commands again. Passed 69 unit and 103 integration cases with no skips, warnings or errors. Completed files currently remain until restart. Next add timed and count-based eviction, cleanup retry and end-to-end coverage in Batch C.

### 2026-12-21 - Step 2.5 Batch A

Started at b661964 on feature/runtime-data-flow. Baseline restore, Release build, tests (56 unit and 83 integration) and format verification passed. Saved the approved specification and adjusted the ignore rule that hid it. ExecutionManager resolves immutable parameters before admission. RuntimeInputs projects successful task snapshots. Payload counts compact JSON before dispatch and publication. Updated the obsolete unsupported_binding expectation and disposal count. Ran dotnet format FlowEngine.sln --no-restore, dotnet build FlowEngine.sln -c Release --no-restore, dotnet test FlowEngine.sln -c Release --no-build and dotnet format FlowEngine.sln --verify-no-changes --no-restore. All passed with 69 unit and 91 integration cases, no skips, warnings or errors. Next implement staged artifact storage and authorization in Batch B. No blockers.

### 2026-12-19 - PR 3 pre-merge hardening

Started at 2ff8228 on feature/execution-engine-core with a clean tree. Restore and Release build passed. Baseline tests passed 54 unit and 69 integration cases. Split aggregate files by responsibility, centralized friend assemblies and retained namespaces and project boundaries. Hardened worker recovery, cancellation ordering, disposal diagnostics, domain validation and plan consistency. See the [runtime design](../architecture/execution-engine.md).

[Run 50457120225](https://github.com/jyotinayan99/FlowEngine/actions/runs/50457120225) failed checkout with Git exit 128. The missing 64-digit value matched the advertised PR merge object on inspection. Checkout v4 recognized only 40-digit commit inputs. This supports a SHA-256 compatibility issue. Availability at failure time cannot be established. Switched to checkout v7 and setup-dotnet v6 with unchanged ref semantics and SDK. Hosted rerun remains pending.

Final dotnet restore FlowEngine.sln, dotnet build FlowEngine.sln -c Release --no-restore, dotnet test FlowEngine.sln -c Release --no-build and dotnet format FlowEngine.sln --verify-no-changes --no-restore passed. Zero warnings or errors, 56 unit and 83 integration tests passed without skips. Next verify hosted PR checkout after publication, then agree Phase 2B binding semantics.

### 2026-12-19 - Phase 2A in-memory execution

Started at 49d80cf on feature/execution-engine-core with a clean tree. Phase 1 (local phase-01.md) delivered v0.1.0 validation and planning. See the [roadmap](../ROADMAP.md), [specification](../specifications/phase-02/specification.md), [design](../architecture/execution-engine.md) and [ADR 0005](../decisions/0005-in-memory-execution.md).

**Implemented** Steps 2.1 through 2.4 cover immutable execution state, explicit scoped handlers, literal inputs, isolated outputs, incremental trigger scheduling, bounded admission, cancellation and hosted shutdown. API references Infrastructure for composition. No execution endpoints.

**Verification** Baseline Release build was clean with 49 unit and 58 integration tests. Domain and scheduler iterations reached 50 then 53 unit tests. The first runtime integration pass added 10 passing cases. Final commands follow.

- dotnet restore FlowEngine.sln succeeded.
- dotnet build FlowEngine.sln -c Release --no-restore succeeded with zero warnings and errors.
- dotnet test FlowEngine.sln -c Release --no-build passed 54 unit and 69 integration tests with no skips.
- dotnet format FlowEngine.sln --verify-no-changes --no-restore passed after renaming the timeout field. Automatic formatting could not fix IDE1006.
- git diff --check passed. Reviewed new files separately. Local CI commands only.

Review found stale Running snapshots while cancellation was pending. The handle now projects Cancelling while the handler unwinds. Repaired punctuation lost in shell encoding.

**Designed but not implemented** The attempt collection permits future numbering. Only attempt 1 is allowed today. Runtime input resolution has a substitution boundary.

**Pending design** Parameter and producer-output lookup, missing values, retention, output limits and production handler contracts.

**Deferred** Retries, parallel tasks, timeouts, persistence, recovery, distributed workers and execution HTTP contracts.

**Known limitations** Runs are process-local. Cancellation is cooperative. No production handlers ship. Nonliteral bindings fail preparation. The pending queue uses a linked FIFO with async notification for immediate cancellation removal.

**Next action** No current implementation blocker. Agree Phase 2B binding and output semantics, then implement and test them with built-in handlers. Phase 2 and v0.2.0 remain open. No commits, pushes, merges or tag changes.
