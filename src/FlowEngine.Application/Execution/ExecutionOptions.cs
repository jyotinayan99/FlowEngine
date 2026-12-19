using FlowEngine.Domain.Workflows;

namespace FlowEngine.Application.Execution;

public sealed class ExecutionOptions
{
    public int MaxConcurrentWorkflows { get; init; } = 3;
    public int MaxQueuedWorkflows { get; init; } = 100;
    public bool IsValid => MaxConcurrentWorkflows > 0 && MaxQueuedWorkflows > 0;
}
