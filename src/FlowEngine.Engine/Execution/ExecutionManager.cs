using FlowEngine.Application.Execution;
using FlowEngine.Application.Workflows;
using FlowEngine.Domain.Validation;
using FlowEngine.Domain.Workflows;

namespace FlowEngine.Engine.Execution;

public sealed class ExecutionManager(IWorkflowPlanner planner, ExecutionOptions options, TimeProvider clock,
    IRuntimeInputs inputs, IHandlerRegistry handlers, Action<Guid, string> log) : IExecutionManager
{
    private readonly Lock _gate = new();
    private readonly LinkedList<Coordinator> _pending = new();
    private readonly Dictionary<Guid, Coordinator> _active = new();
    private TaskCompletionSource _available = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? _workers;
    private bool _closing;

    public void Start()
    {
        lock (_gate)
        {
            if (!options.IsValid || _closing || _workers != null) throw new InvalidOperationException();
            _workers = Task.WhenAll(Enumerable.Range(0, options.MaxConcurrentWorkflows).Select(_ => ProcessAsync()));
        }
    }

    public Result<IExecutionHandle> Submit(WorkflowDefinition definition, CancellationToken cancellationToken = default)
    {
        var plan = planner.Plan(definition, cancellationToken);
        if (plan.IsFailure) return Result<IExecutionHandle>.Failure(plan.Errors);
        lock (_gate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_closing || _workers == null)
                return Result<IExecutionHandle>.Failure(new ValidationError("unavailable", "Execution is stopped.", "$"));
            if (_pending.Count >= options.MaxQueuedWorkflows)
                return Result<IExecutionHandle>.Failure(new ValidationError("queue_full", "Execution queue is full.", "$"));
            var run = new Coordinator(definition, plan.Value, clock, inputs, handlers, Report);
            _pending.AddLast(run);
            _available.TrySetResult();
            return Result<IExecutionHandle>.Success(run);
        }
    }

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
            _closing = true;
            foreach (var run in _active.Values) run.RequestStop();
            while (_pending.First is { } node) CancelPending(node);
            _available.TrySetResult();
            return _workers ?? Task.CompletedTask;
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
                    _pending.RemoveFirst();
                    _active.Add(run.Snapshot.ExecutionId, run);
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
                if (!_active.Remove(id))
                {
                    var error = new InvalidOperationException("Active execution registry is inconsistent.");
                    run.Fault(error);
                    throw error;
                }
                Publish(run, run.Stop.IsCancellationRequested);
            }
        }
        finally
        {
            try { if (run.Cancellation != null) await run.Cancellation.ConfigureAwait(false); }
            catch (Exception ex) { Report(id, "cancellation_callback:" + ex.GetType().Name); }
            finally { Dispose(run); }
        }
    }

    private void Publish(Coordinator run, bool cancelled)
    {
        try { run.Finish(cancelled); }
        catch (Exception ex)
        {
            run.Fault(new InvalidOperationException("execution_finalization_failed"));
            Report(run.Snapshot.ExecutionId, "finalization:" + ex.GetType().Name);
        }
    }

    private void Dispose(Coordinator run)
    {
        try { run.Stop.Dispose(); }
        catch (Exception ex) { Report(run.Snapshot.ExecutionId, "disposal:" + ex.GetType().Name); }
    }
}
