using A = FlowEngine.Domain.Execution.TaskAttemptStatus;

namespace FlowEngine.Domain.Execution;

public sealed record TaskAttempt(Guid AttemptId, Guid TaskExecutionId, int AttemptNumber, A Status,
    DateTimeOffset StartedAtUtc, DateTimeOffset? CompletedAtUtc = null, ExecutionFailure? Failure = null)
{
    internal TaskAttempt Finish(A status, DateTimeOffset now, ExecutionFailure? failure)
    {
        if (AttemptId.Version != 7 || TaskExecutionId.Version != 7 || AttemptNumber != 1 ||
            now.Offset != TimeSpan.Zero || StartedAtUtc.Offset != TimeSpan.Zero || CompletedAtUtc != null || Failure != null ||
            Status != A.Running || status is not (A.Succeeded or A.Cancelled or A.Failed)
            || now < StartedAtUtc || (status == A.Failed) != (failure != null))
            throw new InvalidOperationException();
        return this with { Status = status, CompletedAtUtc = now, Failure = failure };
    }
}
