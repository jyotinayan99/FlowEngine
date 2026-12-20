# Run FlowEngine locally

[Project overview](../../README.md) · [Workflow reference](workflows.md) · [JSON Schema](../schemas/workflow.v1.schema.json)

Install the .NET 10 SDK and open a terminal in the repository root. No database, message broker or worker is required. The local API runs without authentication. Keep it on localhost.

## 1. Start the API

```sh
dotnet restore FlowEngine.sln
dotnet run --project src/FlowEngine.Api
```

Leave the API running. The default development profile listens at `http://localhost:5080`. If startup reports a different address, use that address in the commands below.

## 2. Validate a workflow

Open a second terminal in the repository root. In Windows PowerShell, use `curl.exe` in place of `curl`. You can also open [FlowEngine.http](../../examples/FlowEngine.http) in an HTTP client.

```sh
curl http://localhost:5080/health
curl -H "Content-Type: application/json" --data-binary @examples/retail-workflow.json http://localhost:5080/api/v1/workflows/validate
```

The health check should report `Healthy`. The [retail workflow](../../examples/retail-workflow.json) should return HTTP 200 with this summary.

```json
{
  "valid": true,
  "workflowId": "retail-etl",
  "workflowVersion": 1,
  "schemaVersion": 1,
  "taskCount": 6,
  "edgeCount": 5
}
```

## 3. Inspect the execution plan

```sh
curl -H "Content-Type: application/json" --data-binary @examples/retail-workflow.json http://localhost:5080/api/v1/workflows/plan
```

Look for the `stages` field in the response.

```json
[
  ["extract-inventory", "extract-sales"],
  ["merge"],
  ["transform"],
  ["load"],
  ["notify"]
]
```

The two extraction tasks have no prerequisites. Merge depends on both. These stages visualize dependency depth. Calling the endpoint does not run tasks or connect to external systems.

## 4. Try a validation failure

```sh
curl -i -H "Content-Type: application/json" --data-binary @examples/invalid-cycle.json http://localhost:5080/api/v1/workflows/validate
```

Expect HTTP 422 and a `GRAPH_CYCLE_DETECTED` error with the cycle path. For smaller valid examples, try [one task](../../examples/minimal.json), [a chain](../../examples/linear.json) or [parallel branches](../../examples/parallel.json).

## API reference

| Method | Path | Result |
| --- | --- | --- |
| POST | `/api/v1/workflows/validate` | Workflow identity, validity, task count and edge count |
| POST | `/api/v1/workflows/plan` | Roots, terminal tasks, topological order, stages and edges |
| GET | `/health` | Service health |
| GET | `/api/v1/system/info` | Service name and environment |
| GET | `/openapi/v1.json` | OpenAPI document in Development |

## Build and test

Stop the API with Ctrl+C in the first terminal. After restoring dependencies, run the same checks as [GitHub Actions](../../.github/workflows/ci.yml).

```sh
dotnet build FlowEngine.sln -c Release --no-restore
dotnet test FlowEngine.sln -c Release --no-build
dotnet format FlowEngine.sln --verify-no-changes --no-restore
```

The ASP.NET Core host uses Newtonsoft.Json for workflow contracts. Tests use xUnit and WebApplicationFactory.

## Local artifact storage

At startup the host opens a dedicated directory under the current account's LocalApplicationData folder at `FlowEngine/artifacts`. For a separate instance or a machine without a local application data folder, set `Execution__Artifacts__Root` to a distinct absolute path before starting. Use an empty directory with private write access and no links or junctions. The host creates missing directories. Never point this setting at a shared data folder.

A second host using the same directory fails startup. Stop the first instance before restarting. Startup removes abandoned managed files from a marked store. Keep valuable data elsewhere. See [runtime settings](../architecture/artifact-system.md#configuration) for quotas and expiry.
