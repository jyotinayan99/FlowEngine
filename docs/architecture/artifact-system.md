# Managed artifacts

The engine assigns UUIDv7 identities and UTC timestamps. Each reference records its execution, producer task and attempt, metadata and measured byte count. ITaskArtifacts restricts access per attempt. The coordinator uses IArtifactStore for staging, finalization, reads and deletion. Infrastructure supplies FileSystemArtifactStore. See [publication](runtime-data-flow.md#publication-and-transfer).

For large content use `context.Artifacts.CreateAsync(source, metadata, token)`. Check Result before accessing Value. The caller owns source. Return the reference's ToJson() as a complete named output. An example follows.

```json
{"kind":"flowengine.artifact","artifactId":"019b37ca-f280-7000-8000-000000000001"}
```

Use ArtifactReference.TryParse on a complete bound input, then context.Artifacts.Resolve(id) for authoritative metadata and OpenReadAsync(reference, token) for a stream. Dispose the stream after reading. The attempt closes abandoned readers. A literal, parameter, nested object or guessed ID confers no authority. A consumer may forward an authorized envelope unchanged. The original execution, task and attempt retain ownership. Malformed reserved outputs fail. External references remain ordinary JSON and external files are never managed. Registered handlers are trusted .NET code.

The store uses an exclusive versioned .flowengine-store marker and flat execution UUID and artifact UUID filename pairs. Display names never enter paths. It rejects unmarked nonempty roots, incompatible markers and links. Restrict directory access to the service account. The provider checks paths but cannot protect against privileged concurrent filesystem changes. Stream chunks reserve quota under a storage lock. Writing, staged, published and pending deletion files remain charged until deletion. Physical staging and renames are local operations. Visibility is atomic within the engine. A crash can leave files that the next exclusive startup removes.

## Configuration

| Execution.Artifacts setting | Default |
| --- | --- |
| Root | LocalApplicationData/FlowEngine/artifacts |
| MaxArtifactBytes | 536870912 |
| MaxExecutionArtifactBytes | 2147483648 |
| MaxTotalArtifactBytes | 10737418240 |
| MaxArtifactsPerExecution | 128 |
| TransferBufferBytes | 65536 |
| CompletedArtifactTtl | 01:00:00 |
| MaxCompletedArtifactExecutions | 100 |
| CleanupInterval | 00:01:00 |

Use [environment configuration](../guides/getting-started.md#local-artifact-storage). Storage errors use safe codes for quota, write, read, missing file, denied access, invalid reference, commit and cleanup. Handlers should propagate unsuccessful operations as safe task failures.

## Lifetime and Step 2.8

Only completed artifact-owning executions enter the temporary retention queue. Completion time and then completion sequence determine oldest-first eviction. Count eviction occurs at completion. A periodic sweep expires entries and retries failed deletions once per interval. Cleanup diagnostics include execution and artifact IDs. A pending deletion rejects new readers and keeps its quota. Cleanup never changes terminal workflow status. Shutdown stops the sweep and drains workers before releasing the root.

Step 2.8 will own expiration and call the internal expiry boundary. Planned history defaults are CompletedExecutionTtl of 60 minutes, MaxCompletedExecutions of 100, MaxRetainedOutputBytes of 256 MiB and CleanupInterval of 60 seconds. There is no history repository, durable recovery, execution API or production connector in Step 2.5.

## Failure boundaries

Artifact operations expose safe Result diagnostics during handler execution. A handler can propagate an allowed category and recoverability with the structured Fail overload. Commit exceptions become artifact_commit_failed before publication. Before publishing failure or cancellation the coordinator rolls back unpublished artifacts, including failed writes. A required cleanup failure takes precedence over cancellation. If a primary failure already exists, cleanup adds a bounded related diagnostic. Pending deletions remain charged until a later sweep succeeds. Unused-file deletion after success and retention cleanup are operational diagnostics only. They cannot change a published result.
