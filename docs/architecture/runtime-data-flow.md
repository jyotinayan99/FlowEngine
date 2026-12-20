# Runtime data flow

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

See [managed artifacts](artifact-system.md) for streaming and authorization. Inputs belong to the attempt. Parameters and scheduling data live with the coordinator. Callers can retain immutable snapshots.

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

## Diagnostic limits

Submission and binding failures retain the Result error list and expose an ExecutionFailure diagnostic with the actual stage. FlowEngine:Validation:MaxValidationErrors defaults to 100. An additional observed error sets ErrorsTruncated. An exact fit leaves it false. The coordinator preserves the first error and bounded details on the failed task before any attempt starts. See [failure precedence](execution-engine.md#structured-failures).
