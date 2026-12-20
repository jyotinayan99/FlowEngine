using FlowEngine.Application.Execution;
using FlowEngine.Application.Workflows;
using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Validation;
using FlowEngine.Domain.Workflows;

namespace FlowEngine.Engine.Execution;

public sealed class ExecutionManager(IWorkflowPlanner planner, ExecutionOptions options, TimeProvider clock,
    IRuntimeInputs inputs, IHandlerRegistry handlers, Action<Guid, string> log, WorkflowLimits? limits = null,
    IArtifactStore? store = null, ArtifactOptions? artifactOptions = null) : IExecutionManager
{
    private readonly Lock _gate = new();
    private readonly LinkedList<Coordinator> _pending = new();
    private readonly Dictionary<Guid, Coordinator> _active = new();
    private TaskCompletionSource _available = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? _workers;
    internal ExecutionFailure? FatalFailure { get; private set; }
    private bool _closing;
    private bool _started;
    private readonly CancellationTokenSource _shutdown = new();
    private Task _cleanup = Task.CompletedTask;
    internal ArtifactRetention? Retention { get; private set; }

    public void Start()
    {
        lock (_gate)
        {
            if (!options.IsValid || artifactOptions?.IsValid == false || _closing || _started || _workers != null)
                throw new InvalidOperationException();
            _started = true;
        }
        var acquired = false;
        try
        {
            store?.Initialize();
            acquired = store != null;
            lock (_gate)
            {
                if (_closing) throw new InvalidOperationException();
                if (store != null)
                {
                    Retention = new(store, artifactOptions ?? new(), clock, Report);
                    _cleanup = Retention.RunAsync(_shutdown.Token);
                }
                var pool = Enumerable.Range(0, options.MaxConcurrentWorkflows).Select(_ => ObserveWorkerAsync()).ToArray();
                _workers = SuperviseAsync(Task.WhenAll(pool));
            }
        }
        catch
        {
            if (acquired) store!.Dispose();
            lock (_gate) _started = false;
            throw;
        }
    }

    public Result<IExecutionHandle> Submit(WorkflowDefinition definition, CancellationToken cancellationToken = default)
    {
        return Submit(new WorkflowExecutionRequest(definition, JsonValues.Empty), cancellationToken);
    }

    public Result<IExecutionHandle> Submit(WorkflowExecutionRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
            if (FatalFailure != null) return Unavailable();
        var definition = request.Definition;
        var maxErrors = (limits ?? new WorkflowLimits()).MaxValidationErrors;
        var parameters = RuntimeParameters.Resolve(request, options, maxErrors, cancellationToken);
        if (parameters.IsFailure) return Result<IExecutionHandle>.Failure(parameters.Errors, maxErrors, FailureStage.Submission, parameters.ErrorsTruncated);
        var plan = planner.Plan(definition, cancellationToken);
        if (plan.IsFailure) return Result<IExecutionHandle>.Failure(plan.Errors, maxErrors, FailureStage.Submission);
        lock (_gate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_closing || _workers == null)
                return Unavailable();
            if (_pending.Count >= options.MaxQueuedWorkflows)
                return Result<IExecutionHandle>.Failure([new ValidationError("queue_full", "Execution queue is full.", "$")], maxErrors, FailureStage.Admission);
            var run = new Coordinator(definition, plan.Value, clock, inputs, handlers, Report, parameters.Value, options, maxErrors, store, Retention);
            _pending.AddLast(run);
            _available.TrySetResult();
            return Result<IExecutionHandle>.Success(run.Handle);
        }
    }

    private static Result<IExecutionHandle> Unavailable() =>
        Result<IExecutionHandle>.Failure([new ValidationError("unavailable", "Execution is stopped.", "$")], 1, FailureStage.Admission);

    public bool Cancel(Guid executionId)
    {
        lock (_gate)
        {
            if (_active.TryGetValue(executionId, out var run))
            {
                run.RequestStop();
                return true;
            }
            for (var node = _pending.First; node != null; node = node.Next)
            {
                if (node.Value.Snapshot.ExecutionId != executionId) continue;
                CancelPending(node);
                return true;
            }
            return false;
        }
    }

    private void CancelPending(LinkedListNode<Coordinator> node)
    {
        _pending.Remove(node);
        try { Publish(node.Value, true); }
        finally { Dispose(node.Value); }
    }

    public Task StopAsync()
    {
        lock (_gate)
        {
            BeginClose();
            return _workers ?? Task.CompletedTask;
        }
    }

    // Only the supervisor joins the pool. A worker can initiate closure but never joins itself.
    private async Task SuperviseAsync(Task workers)
    {
        await workers.ConfigureAwait(false);
        // A worker escaping before detachment can leave a registration. No writers remain here.
        Coordinator[] stranded;
        lock (_gate)
        {
            stranded = [.. _active.Values.Distinct()];
            _active.Clear();
        }
        foreach (var run in stranded)
        {
            if (!run.Handle.Completion.IsCompleted)
                run.Fault(new InvalidOperationException("execution_finalization_failed"));
            await SettleAsync(run).ConfigureAwait(false);
        }
        try
        {
            await _shutdown.CancelAsync().ConfigureAwait(false);
            await _cleanup.ConfigureAwait(false);
        }
        catch (Exception ex) { Report(Guid.Empty, "artifact_cleanup_failed:" + ex.GetType().Name); }
        finally
        {
            _shutdown.Dispose();
            try { store?.Dispose(); }
            catch (Exception ex) { Report(Guid.Empty, "artifact_cleanup_failed:" + ex.GetType().Name); }
        }
    }

    private void BeginClose()
    {
        if (_closing) return;
        _closing = true;
        foreach (var run in _active.Values) run.RequestStop();
        while (_pending.First is { } node) CancelPending(node);
        _available.TrySetResult();
    }

    private void Fatal(string message)
    {
        FatalFailure ??= new("execution_invariant", message, FailureStage.Scheduling);
        BeginClose();
    }

    private async Task ObserveWorkerAsync()
    {
        try { await ProcessAsync().ConfigureAwait(false); }
        catch (Exception ex)
        {
            lock (_gate) Fatal("Worker loop failed.");
            Report(Guid.Empty, "execution_invariant:worker:" + ex.GetType().Name);
        }
    }

    private async Task ProcessAsync()
    {
        while (true)
        {
            Coordinator? run;
            Task signal;
            lock (_gate)
            {
                if (_closing) return;
                run = _pending.First?.Value;
                if (run != null)
                {
                    // Retain queue ownership until the active registration succeeds.
                    if (!_active.TryAdd(run.Snapshot.ExecutionId, run))
                    {
                        Fatal("Duplicate active execution registration.");
                        throw new InvalidOperationException();
                    }
                    _pending.RemoveFirst();
                }
                if (_pending.Count == 0 && _available.Task.IsCompleted)
                    _available = new(TaskCreationOptions.RunContinuationsAsynchronously);
                signal = _available.Task;
            }
            if (run == null)
            {
                await signal.ConfigureAwait(false);
                continue;
            }
            await ExecuteAsync(run).ConfigureAwait(false);
        }
    }

    private void Report(Guid id, string diagnostic)
    {
        try { log(id, diagnostic); }
        catch (Exception ex)
        {
            // Diagnostics are best effort. Even custom trace listeners can throw.
            try { System.Diagnostics.Trace.TraceError("Execution {0}: {1}. Logger failed: {2}", id, diagnostic, ex.GetType().Name); }
            catch (Exception) { Interlocked.Increment(ref _lostDiagnostics); }
        }
    }

    private long _lostDiagnostics;
    public long LostDiagnostics => Interlocked.Read(ref _lostDiagnostics);

    private async Task ExecuteAsync(Coordinator run)
    {
        var id = run.Snapshot.ExecutionId;
        try
        {
            try { await run.RunAsync().ConfigureAwait(false); }
            catch (Exception ex) { run.FailOrchestration(ex); }

            // Detach and publish atomically with respect to Cancel and StopAsync.
            lock (_gate)
            {
                if (!_active.TryGetValue(id, out var owned) || !ReferenceEquals(run, owned))
                {
                    Fatal("Active execution registry is inconsistent.");
                    var error = new InvalidOperationException("execution_finalization_failed");
                    run.Fault(error);
                    throw error;
                }
                _active.Remove(id);
                Publish(run, run.Stop.IsCancellationRequested);
            }
        }
        catch
        {
            lock (_gate)
            {
                if (_active.TryGetValue(id, out var current) && ReferenceEquals(current, run))
                {
                    _active.Remove(id);
                    Fatal("Worker lost execution ownership.");
                    run.Fault(new InvalidOperationException("execution_finalization_failed"));
                }
            }
            throw;
        }
        finally { await SettleAsync(run).ConfigureAwait(false); }
    }

    private async Task SettleAsync(Coordinator run)
    {
        Retention?.Drain();
        try { if (run.Cancellation != null) await run.Cancellation.ConfigureAwait(false); }
        catch (Exception ex) { Report(run.Snapshot.ExecutionId, "cancellation_callback:" + ex.GetType().Name); }
        finally { Dispose(run); }
    }

    private void Publish(Coordinator run, bool cancelled)
    {
        try { run.Finish(cancelled); }
        catch (Exception ex)
        {
            run.Fault(new InvalidOperationException("execution_finalization_failed"));
            Report(run.Snapshot.ExecutionId, "execution_finalization_failed:ExecutionFinalization:" + ex.GetType().Name);
        }
    }

    private void Dispose(Coordinator run)
    {
        try { run.Stop.Dispose(); }
        catch (Exception ex) { Report(run.Snapshot.ExecutionId, "disposal:" + ex.GetType().Name); }
    }
}
