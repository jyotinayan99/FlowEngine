using System.Collections.Immutable;
using FlowEngine.Domain.Workflows;
using A = FlowEngine.Domain.Execution.TaskAttemptStatus;
using T = FlowEngine.Domain.Execution.TaskExecutionStatus;

namespace FlowEngine.Domain.Execution;

public sealed record TaskExecution(Guid TaskExecutionId, Guid WorkflowExecutionId, string TaskId, string TaskType,
    DateTimeOffset CreatedAtUtc, T Status, ImmutableArray<TaskAttempt> Attempts, DateTimeOffset? StartedAtUtc = null,
    DateTimeOffset? CompletedAtUtc = null, ExecutionFailure? Failure = null, JsonValues? Outputs = null)
{
    internal TaskExecution Move(T next, DateTimeOffset now, ExecutionFailure? failure = null, JsonValues? outputs = null)
    {
        if (TaskExecutionId.Version != 7 || WorkflowExecutionId.Version != 7 ||
            CreatedAtUtc.Offset != TimeSpan.Zero || now.Offset != TimeSpan.Zero ||
            CompletedAtUtc != null || Failure != null || Outputs != null || Attempts.IsDefault ||
            (Status == T.Running
                ? Attempts.Length != 1 || Attempts[0].TaskExecutionId != TaskExecutionId ||
                    StartedAtUtc != Attempts[0].StartedAtUtc || StartedAtUtc < CreatedAtUtc
                : !Attempts.IsEmpty || StartedAtUtc != null))
            throw new InvalidOperationException();
        if (!((Status, next) is (T.Pending, T.Ready or T.Blocked or T.Cancelled)
            or (T.Ready, T.Running or T.Failed or T.Cancelled)
            or (T.Running, T.Succeeded or T.Failed or T.Cancelled))
            || now < (StartedAtUtc ?? CreatedAtUtc) || (next is T.Failed or T.Blocked) != (failure != null)
            || outputs != null && next != T.Succeeded)
            throw new InvalidOperationException();
        if (next == T.Ready) return this with { Status = next };
        if (next == T.Running) return this with
        {
            Status = next,
            StartedAtUtc = now,
            Attempts = [new(Guid.CreateVersion7(), TaskExecutionId, 1, A.Running, now)]
        };
        var result = next switch { T.Succeeded => A.Succeeded, T.Failed => A.Failed, _ => A.Cancelled };
        return this with
        {
            Status = next,
            CompletedAtUtc = now,
            Failure = failure,
            Outputs = outputs,
            Attempts = Attempts.IsEmpty ? [] : [Attempts[0].Finish(result, now, failure)]
        };
    }
}
