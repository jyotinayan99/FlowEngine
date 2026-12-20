using FlowEngine.Domain.Execution;

namespace FlowEngine.Application.Execution;

public interface ITaskOutputs
{
    bool TryGetOutputs(string taskId, out JsonValues? values);
}
