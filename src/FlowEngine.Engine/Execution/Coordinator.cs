using FlowEngine.Application.Execution;
using FlowEngine.Application.Workflows;
using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Validation;
using FlowEngine.Domain.Workflows;
using S = FlowEngine.Domain.Execution.FailureStage;
using T = FlowEngine.Domain.Execution.TaskExecutionStatus;
using W = FlowEngine.Domain.Execution.WorkflowExecutionStatus;

namespace FlowEngine.Engine.Execution;

internal sealed class Coordinator(WorkflowDefinition definition, ExecutionPlan plan, TimeProvider clock,
    IRuntimeInputs inputs, IHandlerRegistry handlers, Action<Guid, string> log, JsonValues parameters,
    ExecutionOptions options, int maxErrors, IArtifactStore? store, ArtifactRetention? retention) : ITaskOutputs
{
    private readonly Dictionary<Guid, ArtifactReference> _published = [];
    private sealed class OrchestrationException : InvalidOperationException;
    private long _publishedBytes;
    bool ITaskOutputs.TryGetOutputs(string taskId, out JsonValues? values)
    {
        if (!State.Tasks.TryGetValue(taskId, out var producer) || producer.CompletedAtUtc == null) throw new OrchestrationException();
        values = producer.Outputs;
        return values != null;
    }

    internal ExecutionHandle Handle { get; } = new(WorkflowExecution.Create(definition, clock.GetUtcNow()));
    private WorkflowExecution State { get => Handle.State; set => Handle.State = value; }
    internal WorkflowExecution Snapshot => Handle.Snapshot;
    private ExecutionFailure? _failure;
    private S _stage = S.Unknown;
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

    private ExecutionFailure DependencyFailure(string id)
    {
        // Planner adjacency is ordinal. Visit direct parents once at trigger evaluation.
        var details = System.Collections.Immutable.ImmutableArray.CreateBuilder<DependencyFailure>();
        var count = 0;
        foreach (var parent in plan.Dependencies[id])
        {
            var status = State.Tasks[parent].Status;
            if (status == T.Succeeded) continue;
            count++;
            if (details.Count < options.MaxDependencyFailureDetails) details.Add(new(parent, status));
        }
        return new("dependency_failed", "A prerequisite did not succeed.", S.Scheduling)
        { Dependencies = details.ToImmutable(), UnsuccessfulPredecessorCount = count };
    }

    private ExecutionFailure? HandlerFailure(TaskExecutionResult? result)
    {
        if (result == null || result.Failure?.Code.Length > options.MaxFailureCodeLength)
            return new("invalid_result", "Invalid handler result.", S.HandlerExecution);
        var failure = result.Failure;
        var length = options.MaxFailureMessageLength;
        if (failure == null || failure.Message.Length <= length) return failure;
        if (char.IsHighSurrogate(failure.Message[length - 1])) length--;
        return failure with { Message = length == 0 ? "…" : failure.Message[..length] };
    }

    private void Set(string id, T status, ExecutionFailure? failure = null, JsonValues? outputs = null)
    {
        if (status == T.Blocked) failure = DependencyFailure(id);
        var now = Now();
        if (status == T.Running) Stop.Token.ThrowIfCancellationRequested();
        var next = State.Tasks[id].Move(status, now, failure, outputs);
        if (status == T.Failed) _failure ??= failure! with { SourceTaskId = id };
        State = State with { Tasks = State.Tasks.SetItem(id, next) };
    }

    internal async Task RunAsync()
    {
        if (Stop.IsCancellationRequested) return;
        _stage = S.Scheduling;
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
            _stage = S.Scheduling;
            if (!Stop.IsCancellationRequested) scheduler.Notify(id, State.Tasks[id].Status);
        }
    }

    internal void FailOrchestration(Exception ex)
    {
        var invariant = new ExecutionFailure("execution_invariant", "Execution could not advance safely.", _stage);
        _failure = _failure == null ? invariant : invariant.WithRelated(_failure, options.MaxRelatedFailures);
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
        void Capture(ExecutionFailure secondary) =>
            failure = failure == null ? secondary : failure.WithRelated(secondary, options.MaxRelatedFailures);
        _stage = S.InputResolution;
        try
        {
            token.ThrowIfCancellationRequested();
            var values = inputs.Resolve(task, parameters, this, options, maxErrors, token);
            token.ThrowIfCancellationRequested();
            if (values.IsFailure)
            {
                var first = values.Errors[0];
                _stage = S.Scheduling;
                Set(id, T.Failed, new(first.Code, first.Message, S.InputResolution)
                {
                    Errors = [.. values.Errors.Take(maxErrors)],
                    ErrorsTruncated = values.ErrorsTruncated || values.Errors.Length > maxErrors
                });
                return;
            }
            _stage = S.HandlerResolution;
            lease = await handlers.ResolveAsync(task.Type, token);
            token.ThrowIfCancellationRequested();
            if (lease?.Handler == null)
            {
                failure = new("unknown_handler", "No handler is registered for this task type.", _stage);
            }
            else
            {
                var configuration = task.Configuration;
                token.ThrowIfCancellationRequested();
                _stage = S.Scheduling;
                Set(id, T.Running);
                _stage = S.HandlerExecution;
                var attempt = State.Tasks[id].Attempts[0];
                artifacts = new(State.ExecutionId, attempt.AttemptId, task, values.Value, _published, store, clock, token, log, retention);
                result = await lease.Handler.ExecuteAsync(new(State.ExecutionId, attempt.TaskExecutionId, attempt.AttemptId,
                    definition.Id, definition.Version, id, task.Type, attempt.AttemptNumber, configuration, values.Value, artifacts), token);
                failure = HandlerFailure(result);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // No result. Finalize cancellation only after releasing any acquired scope.
        }
        catch (OrchestrationException) { throw; }
        catch (Exception ex) when (_stage != S.Scheduling)
        {
            log(State.ExecutionId, _stage + ":" + ex.GetType().Name);
            var code = _stage switch { S.InputResolution => "input_error", S.HandlerResolution => "resolution_error", _ => "handler_error" };
            failure = new(code, "Task preparation or execution failed.", _stage);
            if (_stage == S.HandlerResolution && ex is HandlerResolutionCleanupException)
                Capture(new("cleanup_error", "Partial handler scope disposal failed.", S.HandlerCleanup));
        }
        finally
        {
            if (artifacts != null)
            {
                await artifacts.CloseAsync(Capture);
            }
            if (lease != null)
            {
                try { await lease.DisposeAsync(); }
                catch (Exception ex)
                {
                    log(State.ExecutionId, "cleanup_error:" + ex.GetType().Name);
                    Capture(new("cleanup_error", "Handler scope disposal failed.", S.HandlerCleanup));
                }
            }
        }
        _stage = S.OutputValidation;
        var succeeded = false;
        try
        {
            long bytes = 0;
            if (failure == null && result?.Outputs is { } outputs)
            {
                try
                {
                    if (outputs.Entries.Count > options.MaxOutputsPerTask || outputs.Entries.Keys.Any(k => !IdentifierValidator.IsValid(k)) ||
                        !Payload.TryMeasure(outputs.Entries, options.MaxTaskOutputBytes, options.MaxRuntimeJsonDepth, default, out bytes))
                        failure = new("task_output_limit_exceeded", "Invalid or oversized outputs.", S.OutputValidation);
                    else failure = artifacts!.Select(outputs);
                    if (failure == null && bytes > options.MaxExecutionOutputBytes - _publishedBytes)
                        failure = new("execution_output_limit_exceeded", "Execution output budget exceeded.", S.OutputValidation);
                }
                catch (Exception ex)
                {
                    log(State.ExecutionId, "invalid_result:" + ex.GetType().Name);
                    failure = new("invalid_result", "Output validation failed.", S.OutputValidation);
                }
            }
            if (failure == null && result != null)
            {
                _stage = S.OutputPublication;
                failure = artifacts!.Commit(_published);
            }
            if (failure != null || result == null)
            {
                // Rollback can turn a cancellation into a failure before the terminal write.
                _stage = S.HandlerCleanup;
                artifacts?.Complete(false, _published, Capture);
                artifacts = null;
                _stage = S.Scheduling;
                Set(id, failure == null ? T.Cancelled : T.Failed, failure);
            }
            else
            {
                Set(id, T.Succeeded, outputs: result.Outputs);
                succeeded = true;
                _publishedBytes += bytes;
            }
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
        _stage = S.ExecutionFinalization;
        if (cancelled && State.Status == W.Running) State = State.Move(W.Cancelling, Now());
        foreach (var task in State.Tasks.Values)
        {
            if (!cancelled && task.Status != T.Succeeded)
                _failure ??= new("execution_invariant", "Incomplete execution.", S.ExecutionFinalization);
            if (task.Status == T.Running)
            {
                _failure ??= new("execution_invariant", "Attempt did not finish.", S.ExecutionFinalization);
                Set(task.TaskId, T.Failed, _failure);
            }
            else if (task.CompletedAtUtc == null) Set(task.TaskId, T.Cancelled);
        }
        State = State.Move(_failure != null ? W.Failed : cancelled ? W.Cancelled : W.Succeeded, Now(), _failure);
        retention?.Retain(State.ExecutionId, State.CompletedAtUtc!.Value, _published.Keys);
        Handle.Finish();
    }
}
