# Workflow format

Send a JSON object with `Content-Type: application/json` to either workflow endpoint. Start with a minimal definition.

```json
{
  "schemaVersion": 1,
  "id": "daily-report",
  "name": "Daily report",
  "version": 1,
  "tasks": [
    { "id": "extract", "name": "Extract", "type": "database.extract" },
    {
      "id": "report",
      "name": "Report",
      "type": "custom.report",
      "inputs": {
        "rows": { "source": "taskOutput", "taskId": "extract", "outputName": "rows" }
      }
    }
  ]
}
```

The report depends on extract through its input. The plan includes the following edge.

```json
{ "source": "extract", "target": "report", "origins": ["dataBinding"] }
```

## Fields and defaults

The route version controls the HTTP API. The required `schemaVersion` is 1. The positive integer `version` identifies a workflow revision together with its `id`.

Workflow and task names must contain non-whitespace text and fit in 256 characters. Optional descriptions allow up to 4,096 characters. Identifiers start with a lowercase ASCII letter and contain up to 128 lowercase ASCII letters, digits, hyphens or underscores. Task types require at least two dot-separated segments within 128 characters.

Supply a nonempty tasks array with unique IDs. Each task needs an id, name and type. Omitted parameters, inputs and configuration default to empty objects. Omitted dependsOn defaults to an empty array. Explicit null is invalid for those fields. Use logical connection references in configuration and keep credentials out of workflow files.

### Inputs

| Source | Additional fields | Meaning |
| --- | --- | --- |
| `literal` | `value` | Any JSON value, including null |
| `parameter` | `name` | A key in workflow parameters |
| `taskOutput` | `taskId`, `outputName` | A named output of another task |

Only the fields for the selected source are allowed. Parameters declare a type of string, integer, number, boolean, object or array. Integers use signed 64-bit tokens and numbers must fit a finite double. The optional required flag defaults to false. Defaults must match the type and cannot be null or appear on required parameters.

### Reading a plan

Explicit prerequisites and task outputs both create edges. Repeating an explicit dependency is invalid. Overlapping origins appear as `["explicit", "dataBinding"]`. The planner chooses the ordinal smallest ready ID at each step. Stages show the longest prerequisite depth. Flattening them can give a different order.

The default trigger is `allSucceeded`. The alternative `allCompleted` permits any terminal outcome. The internal scheduler applies these rules. Validation checks graph structure only. Handler availability, configuration semantics, dynamic output availability, credentials and connectivity remain unchecked.

## Errors

Errors use `application/problem+json` with a traceId, errors array and errorsTruncated flag. Each error includes a code, message and JSON Pointer path. An empty pointer identifies the document. Submit [the cyclic example](../../examples/invalid-cycle.json) to see a 422 with a concrete cycle.

| Status | Cause |
| --- | --- |
| 400 | Invalid JSON, duplicate or unknown fields, incorrect case or incompatible types |
| 413 | Request exceeds the body limit |
| 415 | Unsupported media type |
| 422 | Unsupported schema version, invalid definition, missing reference, cycle or workflow limit |
| 500 | Unexpected internal failure |

## Limits

[Application settings](../../src/FlowEngine.Api/appsettings.json) default to 10,000 tasks, 100,000 effective edges, 256 parameters, 128 inputs per task, 100 reported errors, an 8 MiB body and JSON depth 64. Override settings with environment variables such as `FlowEngine__Validation__MaxTasks`. These are configurable safeguards, not capacity guarantees.

The [Draft 2020-12 schema](../schemas/workflow.v1.schema.json) supports editor validation. The API additionally checks duplicate keys, numeric token representation, task identity, references, graph cycles and configured limits.
