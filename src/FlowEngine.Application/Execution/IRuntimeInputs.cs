using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Workflows;

namespace FlowEngine.Application.Execution;

public interface IRuntimeInputs
{
    JsonValues? Resolve(WorkflowTask task);
    JsonValues? Resolve(WorkflowTask task, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Resolve(task);
    }
}
