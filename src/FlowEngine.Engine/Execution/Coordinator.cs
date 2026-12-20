using FlowEngine.Application.Execution;
using FlowEngine.Application.Workflows;
using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Validation;
using FlowEngine.Domain.Workflows;
using T = FlowEngine.Domain.Execution.TaskExecutionStatus;
using W = FlowEngine.Domain.Execution.WorkflowExecutionStatus;

namespace FlowEngine.Engine.Execution;

internal sealed class Coordinator(WorkflowDefinition definition, ExecutionPlan plan, TimeProvider clock,
    IRuntimeInputs inputs, IHandlerRegistry handlers, Action<Guid, string> log, JsonValues parameters,
    ExecutionOptions options, int maxErrors, IArtifactStore? store, ArtifactRetention? retention) : ITaskOutputs
{
    private readonly Dictionary<Guid, ArtifactReference> _published = [];
    private long _publishedBytes;
    bool ITaskOutputs.TryGetOutputs(string taskId, out JsonValues? values)
    {
        var producer = State.Tasks[taskId];
        if (producer.CompletedAtUtc == null) throw new InvalidOperationException();
        values = producer.Outputs;
        return values != null;
    }

    internal ExecutionHandle Handle { get; } = new(WorkflowExecution.Create(definition, clock.GetUtcNow()));
    private WorkflowExecution State { get => Handle.State; set => Handle.State = value; }
    internal WorkflowExecution Snapshot => Handle.Snapshot;
    private ExecutionFailure? _failure;
    internal CancellationTokenSource Stop { get; } = new();
    internal Task? Cancellation { get; private set; }
    internal void RequestStop()
    {
        Handle.Stopping = true;
        Cancellation ??= Stop.CancelAsync();
    }

    private DateTimeOffset _last = DateTimeOffset.MinValue;
    private DateTimeOffset Now()
    {
        var now = clock.GetUtcNow();
        if (now > _last) _last = now;
        return _last < State.CreatedAtUtc ? State.CreatedAtUtc : _last;
    }

    private void Set(string id, T status, ExecutionFailure? failure = null, JsonValues? outputs = null)
    {
        if (status == T.Blocked) failure = new("dependency_failed", "A prerequisite did not succeed.");
        var now = Now();
        if (status == T.Running) Stop.Token.ThrowIfCancellationRequested();
        var next = State.Tasks[id].Move(status, now, failure, outputs);
        if (status == T.Failed) _failure ??= failure;
        State = State with { Tasks = State.Tasks.SetItem(id, next) };
    }

    internal async Task RunAsync()
    {
        if (Stop.IsCancellationRequested) return;
        var started = Now();
        if (Stop.IsCancellationRequested) return;
        State = State.Move(W.Running, started);
        if (plan.WorkflowId != definition.Id || plan.WorkflowVersion != definition.Version) throw new InvalidOperationException();
        var tasks = definition.Tasks.ToDictionary(t => t.Id, StringComparer.Ordinal);
        var scheduler = new DependencyScheduler(plan, tasks, (id, status) => Set(id, status));
        while (!scheduler.Complete && !Stop.IsCancellationRequested)
        {
            var id = scheduler.Next();
            await DispatchAsync(tasks[id], Stop.Token);
            if (!Stop.IsCancellationRequested) scheduler.Notify(id, State.Tasks[id].Status);
        }
    }

    internal void FailOrchestration(Exception ex)
    {
        _failure = new("execution_invariant", "Execution could not advance safely.");
        log(State.ExecutionId, "orchestration:" + ex.GetType().Name);
    }

    internal void Fault(Exception error)
    {
        retention?.Expire(State.ExecutionId, _published.Keys);
        Handle.Fault(error);
    }

    private async Task DispatchAsync(WorkflowTask task, CancellationToken token)
    {
        var id = task.Id;
        AttemptArtifacts? artifacts = null;
        HandlerLease? lease = null;
        TaskExecutionResult? result = null;
        ExecutionFailure? failure = null;
        var stage = "input_error";
        try
        {
            token.ThrowIfCancellationRequested();
            var values = inputs.Resolve(task, parameters, this, options, maxErrors, token);
            token.ThrowIfCancellationRequested();
            if (values.IsFailure)
            {
                var first = values.Errors[0];
                Set(id, T.Failed, new(first.Code, first.Message) { Errors = values.Errors });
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
                var attempt = State.Tasks[id].Attempts[0];
                artifacts = new(State.ExecutionId, attempt.AttemptId, task, values.Value, _published, store, clock, token, log);
                result = await lease.Handler.ExecuteAsync(new(State.ExecutionId, attempt.TaskExecutionId, attempt.AttemptId,
                    definition.Id, definition.Version, id, task.Type, attempt.AttemptNumber, configuration, values.Value, artifacts), token);
                failure = result == null ? new("invalid_result", "Handler returned no result.") : result.Failure;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // No result. Finalize cancellation only after releasing any acquired scope.
        }
        catch (InvalidOperationException) when (stage == "input_error") { throw; }
        catch (Exception ex)
        {
            log(State.ExecutionId, stage + ":" + ex.GetType().Name);
            failure = new(stage, "Task preparation or execution failed.");
        }
        finally
        {
            if (artifacts != null)
            {
                var cleanup = await artifacts.CloseAsync();
                failure ??= cleanup;
            }
            if (lease != null)
            {
                try { await lease.DisposeAsync(); }
                catch (Exception ex)
                {
                    log(State.ExecutionId, "cleanup_error:" + ex.GetType().Name);
                    failure ??= new("cleanup_error", "Handler scope disposal failed.");
                }
            }
        }
        var succeeded = false;
        try
        {
            long bytes = 0;
            if (failure == null && result?.Outputs is { } outputs)
            {
                if (outputs.Entries.Count > options.MaxOutputsPerTask || outputs.Entries.Keys.Any(k => !IdentifierValidator.IsValid(k)) ||
                    !Payload.TryMeasure(outputs.Entries, options.MaxTaskOutputBytes, options.MaxRuntimeJsonDepth, default, out bytes))
                    failure = new("task_output_limit_exceeded", "Invalid or oversized outputs.");
                else failure = artifacts!.Select(outputs);
                if (failure == null && bytes > options.MaxExecutionOutputBytes - _publishedBytes)
                    failure = new("execution_output_limit_exceeded", "Execution output budget exceeded.");
            }
            if (failure == null && result != null) failure = artifacts!.Commit(_published);
            if (failure != null) Set(id, T.Failed, failure);
            else if (result != null)
            {
                Set(id, T.Succeeded, outputs: result.Outputs);
                succeeded = true;
                _publishedBytes += bytes;
            }
            else Set(id, T.Cancelled);
        }
        finally
        {
            artifacts?.Complete(succeeded, _published);
        }
    }

    // Called under admission lock after dispatch has stopped, or before admission.
    internal void Finish(bool cancelled)
    {
        if (Handle.Completion.IsCompleted) return;
        if (cancelled && State.Status == W.Running) State = State.Move(W.Cancelling, Now());
        foreach (var task in State.Tasks.Values)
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
        State = State.Move(_failure != null ? W.Failed : cancelled ? W.Cancelled : W.Succeeded, Now(), _failure);
        retention?.Retain(State.ExecutionId, State.CompletedAtUtc!.Value, _published.Keys);
        Handle.Finish();
    }
}
