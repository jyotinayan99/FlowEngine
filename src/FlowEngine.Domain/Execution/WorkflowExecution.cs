using System.Collections.Immutable;
using FlowEngine.Domain.Workflows;
using T = FlowEngine.Domain.Execution.TaskExecutionStatus;
using W = FlowEngine.Domain.Execution.WorkflowExecutionStatus;

namespace FlowEngine.Domain.Execution;

public sealed record WorkflowExecution(Guid ExecutionId, string WorkflowId, int WorkflowVersion, DateTimeOffset CreatedAtUtc,
    W Status, ImmutableDictionary<string, TaskExecution> Tasks, DateTimeOffset? StartedAtUtc = null,
    DateTimeOffset? CompletedAtUtc = null, ExecutionFailure? Failure = null)
{
    public ExecutionSummary Summary => new(Tasks.Values);

    internal static WorkflowExecution Create(WorkflowDefinition definition, DateTimeOffset now)
    {
        now = now.ToUniversalTime();
        var id = Guid.CreateVersion7();
        return new(id, definition.Id, definition.Version, now, W.Pending, definition.Tasks.ToImmutableDictionary(t => t.Id,
            t => new TaskExecution(Guid.CreateVersion7(), id, t.Id, t.Type, now, T.Pending, []), StringComparer.Ordinal));
    }

    internal WorkflowExecution Move(W next, DateTimeOffset now, ExecutionFailure? failure = null)
    {
        if (ExecutionId.Version != 7 || WorkflowVersion <= 0 || CreatedAtUtc.Offset != TimeSpan.Zero ||
            now.Offset != TimeSpan.Zero || CompletedAtUtc != null || Failure != null ||
            (Status == W.Pending) != (StartedAtUtc == null) || StartedAtUtc < CreatedAtUtc)
            throw new InvalidOperationException();
        if (next is W.Succeeded or W.Failed or W.Cancelled)
        {
            foreach (var (id, task) in Tasks)
            {
                if (task.TaskId != id || task.WorkflowExecutionId != ExecutionId || task.CreatedAtUtc != CreatedAtUtc ||
                    task.CompletedAtUtc == null || task.CompletedAtUtc > now || task.StartedAtUtc < StartedAtUtc ||
                    task.Status is T.Pending or T.Ready or T.Running ||
                    next == W.Succeeded && task.Status != T.Succeeded ||
                    next == W.Cancelled && task.Status == T.Failed)
                    throw new InvalidOperationException();
            }
        }
        if (!((Status, next) is (W.Pending, W.Running or W.Cancelled)
            or (W.Running, W.Cancelling or W.Succeeded or W.Failed)
            or (W.Cancelling, W.Cancelled or W.Failed))
            || now < (StartedAtUtc ?? CreatedAtUtc) || (next == W.Failed) != (failure != null))
            throw new InvalidOperationException();
        return this with
        {
            Status = next,
            StartedAtUtc = next == W.Running ? now : StartedAtUtc,
            CompletedAtUtc = next is W.Running or W.Cancelling ? null : now,
            Failure = failure
        };
    }
}
