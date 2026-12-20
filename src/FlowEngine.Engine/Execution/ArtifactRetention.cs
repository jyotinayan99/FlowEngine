using System.Collections.Concurrent;
using FlowEngine.Application.Execution;
using FlowEngine.Domain.Execution;

namespace FlowEngine.Engine.Execution;

internal sealed class ArtifactRetention(IArtifactStore store, ArtifactOptions options, TimeProvider clock,
    Action<Guid, string> report)
{
    private readonly Lock _gate = new();
    private readonly PriorityQueue<ArtifactKey[], (DateTimeOffset Time, long Order)> _completed = new();
    private readonly ConcurrentQueue<ArtifactKey> _expired = new();
    private readonly ConcurrentDictionary<ArtifactKey, byte> _retry = new();
    private long _order;

    internal void Retain(Guid execution, DateTimeOffset at, ICollection<Guid> ids)
    {
        if (ids.Count == 0) return;
        lock (_gate)
        {
            _completed.Enqueue(ids.Select(id => new ArtifactKey(execution, id)).ToArray(), (at, _order++));
            while (_completed.Count > options.MaxCompletedArtifactExecutions)
                foreach (var key in _completed.Dequeue()) _expired.Enqueue(key);
        }
    }

    // Step 2.8 can signal expiry here when it owns completed execution history.
    internal void Expire(Guid execution, IEnumerable<Guid> ids)
    {
        foreach (var id in ids) _expired.Enqueue(new(execution, id));
    }

    internal void Drain()
    {
        while (_expired.TryDequeue(out var key)) Delete(key);
    }

    internal bool Delete(ArtifactKey key, FailureStage stage = FailureStage.RetentionCleanup)
    {
        try
        {
            if (store.Delete(key).IsSuccess) return true;
        }
        catch (Exception ex)
        {
            report(key.ExecutionId, $"artifact_cleanup_failed:{key.ArtifactId}:{stage}:{ex.GetType().Name}");
            _retry.TryAdd(key, 0);
            return false;
        }
        _retry.TryAdd(key, 0);
        report(key.ExecutionId, $"artifact_cleanup_failed:{key.ArtifactId}");
        return false;
    }

    internal void Sweep()
    {
        var now = clock.GetUtcNow();
        lock (_gate)
        {
            while (_completed.TryPeek(out _, out var priority) && now - priority.Time >= options.CompletedArtifactTtl)
                foreach (var key in _completed.Dequeue()) _expired.Enqueue(key);
        }
        // One retry on the next scheduled tick. The store keeps reservations until deletion.
        foreach (var pending in store.PendingDeletion().Union(_retry.Keys).ToArray())
        {
            _retry.TryRemove(pending, out _);
            Delete(pending);
        }
        Drain();
    }

    internal async Task RunAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(options.CleanupInterval, clock);
        try
        {
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                try { Sweep(); }
                catch (Exception ex) { report(Guid.Empty, "artifact_cleanup_failed:RetentionCleanup:" + ex.GetType().Name); }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { /* Host shutdown. */ }
    }
}
