using FlowEngine.Domain.Validation;
using FlowEngine.Domain.Workflows;

namespace FlowEngine.Application.Execution;

public interface IExecutionManager
{
    Result<IExecutionHandle> Submit(WorkflowDefinition definition, CancellationToken cancellationToken = default);
    Result<IExecutionHandle> Submit(WorkflowExecutionRequest request, CancellationToken cancellationToken = default);
    bool Cancel(Guid executionId);
}
