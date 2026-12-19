using FlowEngine.Application.Execution;
using FlowEngine.Application.Workflows;
using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Workflows;
using T = FlowEngine.Domain.Execution.TaskExecutionStatus;
using W = FlowEngine.Domain.Execution.WorkflowExecutionStatus;

namespace FlowEngine.Engine.Execution;

internal sealed class Coordinator(WorkflowDefinition definition, ExecutionPlan plan, TimeProvider clock,
    IRuntimeInputs inputs, IHandlerRegistry handlers, Action<Guid, string> log) : IExecutionHandle
{
    private volatile WorkflowExecution _state = WorkflowExecution.Create(definition, clock.GetUtcNow());
    private readonly TaskCompletionSource<WorkflowExecution> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private ExecutionFailure? _failure;
    public WorkflowExecution Snapshot
    {
        get
        {
            var snapshot = _state;
            // Project the signal while the sole writer is awaiting a handler.
            return snapshot.Status == W.Running && Stop.IsCancellationRequested
                ? snapshot.Move(W.Cancelling, snapshot.StartedAtUtc!.Value) : snapshot;
        }
    }
    public Task<WorkflowExecution> Completion => _completion.Task;
    internal CancellationTokenSource Stop { get; } = new();
    internal Task? Cancellation { get; private set; }
    internal void RequestStop() => Cancellation ??= Stop.CancelAsync();

    private DateTimeOffset _last = DateTimeOffset.MinValue;
    private DateTimeOffset Now()
    {
        var now = clock.GetUtcNow();
        if (now > _last) _last = now;
        return _last < _state.CreatedAtUtc ? _state.CreatedAtUtc : _last;
    }

    private void Set(string id, T status, ExecutionFailure? failure = null, JsonValues? outputs = null)
    {
        if (status == T.Blocked) failure = new("dependency_failed", "A prerequisite did not succeed.");
        var now = Now();
        if (status == T.Running) Stop.Token.ThrowIfCancellationRequested();
        var next = _state.Tasks[id].Move(status, now, failure, outputs);
        if (status == T.Failed) _failure ??= failure;
        _state = _state with { Tasks = _state.Tasks.SetItem(id, next) };
    }

    internal async Task RunAsync()
    {
        if (Stop.IsCancellationRequested) return;
        var started = Now();
        if (Stop.IsCancellationRequested) return;
        _state = _state.Move(W.Running, started);
        if (plan.WorkflowId != definition.Id || plan.WorkflowVersion != definition.Version) throw new InvalidOperationException();
        var tasks = definition.Tasks.ToDictionary(t => t.Id, StringComparer.Ordinal);
        var scheduler = new DependencyScheduler(plan, tasks, (id, status) => Set(id, status));
        while (!scheduler.Complete && !Stop.IsCancellationRequested)
        {
            var id = scheduler.Next();
            await DispatchAsync(tasks[id], Stop.Token);
            if (!Stop.IsCancellationRequested) scheduler.Notify(id, _state.Tasks[id].Status);
        }
    }

    internal void FailOrchestration(Exception ex)
    {
        _failure = new("execution_invariant", "Execution could not advance safely.");
        log(_state.ExecutionId, "orchestration:" + ex.GetType().Name);
    }

    internal void Fault(Exception error) => _completion.TrySetException(error);

    private async Task DispatchAsync(WorkflowTask task, CancellationToken token)
    {
        var id = task.Id;
        HandlerLease? lease = null;
        TaskExecutionResult? result = null;
        ExecutionFailure? failure = null;
        var stage = "input_error";
        try
        {
            token.ThrowIfCancellationRequested();
            var values = inputs.Resolve(task, token);
            token.ThrowIfCancellationRequested();
            if (values == null)
            {
                Set(id, T.Failed, new("unsupported_binding", "Only literal inputs are supported."));
                return;
            }
            stage = "resolution_error";
            lease = await handlers.ResolveAsync(task.Type, token);
            token.ThrowIfCancellationRequested();
            if (lease?.Handler == null)
            {
                failure = new("unknown_handler", "No handler is registered for this task type.");
            }
            else
            {
                var configuration = task.Configuration;
                token.ThrowIfCancellationRequested();
                Set(id, T.Running);
                stage = "handler_error";
                var attempt = _state.Tasks[id].Attempts[0];
                result = await lease.Handler.ExecuteAsync(new(_state.ExecutionId, attempt.TaskExecutionId, attempt.AttemptId,
                    definition.Id, definition.Version, id, task.Type, attempt.AttemptNumber, configuration, values), token);
                failure = result == null ? new("invalid_result", "Handler returned no result.") : result.Failure;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // No result. Finalize cancellation only after releasing any acquired scope.
        }
        catch (Exception ex)
        {
            log(_state.ExecutionId, stage + ":" + ex.GetType().Name);
            failure = new(stage, "Task preparation or execution failed.");
        }
        finally
        {
            if (lease != null)
            {
                try { await lease.DisposeAsync(); }
                catch (Exception ex)
                {
                    log(_state.ExecutionId, "cleanup_error:" + ex.GetType().Name);
                    failure ??= new("cleanup_error", "Handler scope disposal failed.");
                }
            }
        }
        if (failure != null) Set(id, T.Failed, failure);
        else if (result != null) Set(id, T.Succeeded, outputs: result.Outputs);
        else Set(id, T.Cancelled);
    }

    // Called under admission lock after dispatch has stopped, or before admission.
    internal void Finish(bool cancelled)
    {
        if (_completion.Task.IsCompleted) return;
        if (cancelled && _state.Status == W.Running) _state = _state.Move(W.Cancelling, Now());
        foreach (var task in _state.Tasks.Values)
        {
            if (!cancelled && task.Status != T.Succeeded)
                _failure ??= new("execution_invariant", "Incomplete execution.");
            if (task.Status == T.Running)
            {
                _failure ??= new("execution_invariant", "Attempt did not finish.");
                Set(task.TaskId, T.Failed, _failure);
            }
            else if (task.CompletedAtUtc == null) Set(task.TaskId, T.Cancelled);
        }
        _state = _state.Move(_failure != null ? W.Failed : cancelled ? W.Cancelled : W.Succeeded, Now(), _failure);
        _completion.SetResult(_state);
    }
}
