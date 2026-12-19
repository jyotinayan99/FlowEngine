using FlowEngine.Application.Execution;
using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Workflows;

namespace FlowEngine.Engine.Execution;

public sealed class LiteralInputs : IRuntimeInputs
{
    public JsonValues? Resolve(WorkflowTask task) => task.Inputs.Values.All(x => x is LiteralBinding)
        ? new(task.Inputs.ToDictionary(p => p.Key, p => ((LiteralBinding)p.Value).Value, StringComparer.Ordinal)) : null;
}
