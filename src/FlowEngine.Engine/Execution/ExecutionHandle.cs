using FlowEngine.Application.Execution;
using FlowEngine.Domain.Execution;
using W = FlowEngine.Domain.Execution.WorkflowExecutionStatus;

namespace FlowEngine.Engine.Execution;

// A retained handle must not keep the coordinator, manager, plan or parameters alive.
internal sealed class ExecutionHandle(WorkflowExecution initial) : IExecutionHandle
{
    private readonly TaskCompletionSource<WorkflowExecution> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal volatile WorkflowExecution State = initial;
    internal volatile bool Stopping;
    public WorkflowExecution Snapshot
    {
        get
        {
            var snapshot = State;
            return snapshot.Status == W.Running && Stopping
                ? snapshot.Move(W.Cancelling, snapshot.StartedAtUtc!.Value) : snapshot;
        }
    }
    public Task<WorkflowExecution> Completion => _completion.Task;
    internal void Finish() => _completion.SetResult(State);
    internal void Fault(Exception error) => _completion.TrySetException(error);
}
