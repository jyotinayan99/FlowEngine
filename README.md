# FlowEngine

FlowEngine turns JSON workflow definitions into deterministic dependency plans. Its ASP.NET Core API validates workflows, reports cycles and shows which tasks can run independently.

**Latest release [v0.1.0](docs/CHANGELOG.md)** includes validation and planning. The development branch also supports in-process execution with scoped handlers, typed parameters, named outputs and temporary streamed artifacts. Workflow HTTP routes only validate and plan.

## Quick start

Install the .NET 10 SDK. The development host needs a private [local artifact directory](docs/guides/getting-started.md#local-artifact-storage).

```sh
dotnet restore FlowEngine.sln
dotnet run --project src/FlowEngine.Api
```

In another terminal, [try the retail workflow](docs/guides/getting-started.md) or open the [HTTP examples](examples/FlowEngine.http). The stack uses C#, ASP.NET Core, Newtonsoft.Json and xUnit.

[Documentation](docs/README.md) · [Workflow format](docs/guides/workflows.md) · [Status](docs/STATUS.md) · [Roadmap](docs/ROADMAP.md) · [Apache License 2.0](LICENSE)
