using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Validation;
using FlowEngine.Domain.Workflows;

namespace FlowEngine.Application.Execution;

public interface IRuntimeInputs
{
    Result<JsonValues> Resolve(WorkflowTask task, JsonValues parameters, ITaskOutputs outputs,
        ExecutionOptions options, int maxErrors, CancellationToken token);
}
