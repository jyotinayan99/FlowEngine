using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Workflows;

namespace FlowEngine.Application.Execution;

public interface IExecutionHandle
{
    WorkflowExecution Snapshot { get; }
    Task<WorkflowExecution> Completion { get; }
}
