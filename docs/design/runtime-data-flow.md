# Runtime data flow and temporary artifacts

Step 2.5 extends [in-process execution](phase-02-execution-engine.md). HTTP validation and planning remain stateless. v0.1.0 is released. Phase 2 and v0.2.0 remain in development.

## Submission and resolution

Call `manager.Submit(new WorkflowExecutionRequest(definition, parameters), token)` with a JsonValues collection. The original overload supplies JsonValues.Empty. Submission validates explicit values before admission and resolves defaults once. A supplied value wins. Missing required, unknown, mismatched and explicitly null parameters produce parameter_required, parameter_unknown, parameter_type_mismatch and parameter_null_not_allowed. Matching uses the definition factory's strict JSON rules, including signed 64-bit integers and finite numbers. Arrays and objects may contain nulls. Invalid nested tokens, depth or size reject the collection with runtime_parameter_limit_exceeded. Diagnostics use ordinal names and the configured FlowEngine validation error cap. Submission cancellation ends at acceptance.

The coordinator owns the definition, plan, resolved parameters, budget and artifact catalogue. Successful task snapshots double as the output index. RuntimeInputs receives a read-only task lookup, limits and parameters explicitly. It resolves ready tasks in ordinal input order before creating a handler scope or attempt. Handlers receive their own configuration, immutable inputs and attempt capabilities. Read() returns a defensive copy. The separate handle retains snapshots without retaining the coordinator.

| Binding or value | Outcome |
| --- | --- |
| Literal or published JSON null, false, zero, empty string, object or array | Exact JSON value |
| Omitted optional parameter without default | Absent until referenced, then parameter_value_missing |
| Successful producer missing a key | task_output_missing |
| Failed or blocked prerequisite | allSucceeded blocks after all parents finish. allCompleted permits preparation but a required output yields task_output_unavailable |
| Nonterminal producer at resolution | execution_invariant |

Preparation failure creates no attempt. The first diagnostic identifies the failure and Errors carries the bounded list. A failure leaves independent branches runnable. Already successful outputs survive later failures or cancellation. An unrequested cancellation exception fails the attempt. A late successful handler result can still publish after cancellation. The workflow cancels unless failure takes precedence.

## Publication and transfer

Return named JSON through TaskExecutionResult.Success. After scope disposal the coordinator checks output identifiers, count, supported tokens, depth, bytes, artifact ownership and cumulative budget. It finalizes selected files before publishing the complete result. The single writer updates the catalogue before scheduling a consumer. A failed commit compensates all new files for that attempt. Unused files are discarded. Previously published files stay intact.

For large content use `context.Artifacts.CreateAsync(source, metadata, token)`. Check Result before accessing Value. The caller owns source. Return the reference's ToJson() as a complete named output. An example follows.

```json
{"kind":"flowengine.artifact","artifactId":"019b37ca-f280-7000-8000-000000000001"}
```

Use ArtifactReference.TryParse on a complete bound input, then context.Artifacts.Resolve(id) for authoritative metadata and OpenReadAsync(reference, token) for a stream. Dispose the stream after reading. The attempt closes abandoned readers. A literal, parameter, nested object or guessed ID confers no authority. A consumer may forward an authorized envelope unchanged. The original execution, task and attempt retain ownership. Malformed reserved outputs fail. External references remain ordinary JSON and external files are never managed. Registered handlers are trusted .NET code.

The store uses an exclusive versioned .flowengine-store marker and flat execution UUID and artifact UUID filename pairs. Display names never enter paths. It rejects unmarked nonempty roots, incompatible markers and links. Restrict directory access to the service account. The provider checks paths but cannot protect against privileged concurrent filesystem changes. Stream chunks reserve quota under a storage lock. Writing, staged, published and pending deletion files remain charged until deletion. Physical staging and renames are local operations. Visibility is atomic within the engine. A crash can leave files that the next exclusive startup removes.

## Configuration

Settings below are positive. Byte limits include equality. Inline limits count compact Newtonsoft UTF-8 JSON with names, escaping, delimiters and nulls. Depth includes the outer collection. These are logical budgets. Cloning, object overhead and handler allocations can consume more memory. No truncation or automatic spilling occurs.

| Execution setting | Default |
| --- | ---: |
| MaxRuntimeParameterBytes | 8388608 |
| MaxTaskInputBytes | 8388608 |
| MaxTaskOutputBytes | 4194304 |
| MaxExecutionOutputBytes | 67108864 |
| MaxOutputsPerTask | 128 |
| MaxRuntimeJsonDepth | 64 |

Submitted and default-expanded collections must both fit. task_input_limit_exceeded fails preparation. Invalid or oversized outputs yield task_output_limit_exceeded. execution_output_limit_exceeded fails the producing attempt. Each published collection counts once regardless of fan-out.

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

Use [environment configuration](../getting-started.md#local-artifact-storage). Storage errors use safe codes for quota, write, read, missing file, denied access, invalid reference, commit and cleanup. Handlers should propagate unsuccessful operations as safe task failures.

## Lifetime and Step 2.8

Inputs last through the attempt. The engine releases resolved parameters and scheduling data when the coordinator finishes. Callers may retain immutable snapshots. Only completed artifact-owning executions enter the temporary retention queue. Completion time and then completion sequence determine oldest-first eviction. Count eviction occurs at completion. A periodic sweep expires entries and retries failed deletions once per interval. Cleanup diagnostics include execution and artifact IDs. A pending deletion rejects new readers and keeps its quota. Cleanup never changes terminal workflow status. Shutdown stops the sweep and drains workers before releasing the root.

Step 2.8 will own expiration and call the internal expiry boundary. Planned history defaults are CompletedExecutionTtl of 60 minutes, MaxCompletedExecutions of 100, MaxRetainedOutputBytes of 256 MiB and CleanupInterval of 60 seconds. There is no history repository, durable recovery, execution API or production connector in Step 2.5.
