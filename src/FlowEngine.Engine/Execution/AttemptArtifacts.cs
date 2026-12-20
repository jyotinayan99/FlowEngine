using FlowEngine.Application.Execution;
using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Validation;
using FlowEngine.Domain.Workflows;

namespace FlowEngine.Engine.Execution;

internal sealed class AttemptArtifacts : ITaskArtifacts
{
    private readonly Dictionary<Guid, ArtifactReference> _authorized = [];
    private readonly Dictionary<Guid, ArtifactReference> _staged = [];
    private readonly SortedSet<Guid> _selected = [];
    private readonly List<Stream> _readers = [];
    private readonly SemaphoreSlim _operations = new(1);
    private readonly Action<Guid, string> _report;
    private readonly ArtifactRetention? _retention;
    private readonly Guid _execution;
    private readonly Guid _attempt;
    private readonly string _task;
    private readonly TimeProvider _clock;
    private readonly IArtifactStore? _store;
    private readonly CancellationToken _stop;
    private volatile bool _closed;
    private bool _writeCleanupFailed;

    internal AttemptArtifacts(Guid execution, Guid attempt, WorkflowTask task, JsonValues inputs,
        IReadOnlyDictionary<Guid, ArtifactReference> published, IArtifactStore? store, TimeProvider clock, CancellationToken stop,
        Action<Guid, string> report, ArtifactRetention? retention)
    {
        _report = report;
        _retention = retention;
        (_execution, _attempt, _task, _clock, _store, _stop) = (execution, attempt, task.Id, clock, store, stop);
        foreach (var (name, binding) in task.Inputs)
        {
            if (binding is TaskOutputBinding && ArtifactReference.TryParse(inputs.Entries[name], out var id) &&
                published.TryGetValue(id, out var reference) && reference.ExecutionId == execution)
                _authorized[id] = reference;
        }
    }

    private static Result<T> Error<T>(string code) => Result<T>.Failure(
        [new ValidationError(code, "Artifact operation failed.", "/artifact")], 1, FailureStage.HandlerExecution);
    private static Result<T> Denied<T>() => Error<T>("artifact_access_denied");

    public Result<ArtifactReference> Resolve(Guid artifactId) =>
        !_closed && _authorized.TryGetValue(artifactId, out var reference)
            ? Result<ArtifactReference>.Success(reference) : Denied<ArtifactReference>();

    public async Task<Result<ArtifactReference>> CreateAsync(Stream content, ArtifactMetadata metadata, CancellationToken token = default)
    {
        if (_closed || _store == null) return Denied<ArtifactReference>();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, _stop);
        await _operations.WaitAsync(linked.Token);
        try
        {
            if (_closed) return Denied<ArtifactReference>();
            if (metadata == null || content == null)
                return Error<ArtifactReference>("artifact_reference_invalid");
            var id = Guid.CreateVersion7();
            var created = _clock.GetUtcNow();
            var key = new ArtifactKey(_execution, id);
            Result<long> written;
            try { written = await _store.StageAsync(key, content, linked.Token); }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                RollBackWrite(key);
                throw;
            }
            catch (Exception ex)
            {
                _report(_execution, "artifact_write_failed:" + ex.GetType().Name);
                RollBackWrite(key);
                return Error<ArtifactReference>("artifact_write_failed");
            }
            if (written.IsFailure)
            {
                CheckPendingWrite(key);
                return Result<ArtifactReference>.Failure(written.Errors, 1, FailureStage.HandlerExecution);
            }
            var reference = new ArtifactReference(id, _execution, _task, _attempt, metadata, written.Value, created);
            _staged.Add(id, reference);
            return Result<ArtifactReference>.Success(reference);
        }
        finally { _operations.Release(); }
    }

    private void RollBackWrite(ArtifactKey key)
    {
        // The provider may already have attempted deletion in its write-finally block.
        if (!CheckPendingWrite(key))
            _writeCleanupFailed |= !_retention!.Delete(key, FailureStage.HandlerExecution);
    }

    private bool CheckPendingWrite(ArtifactKey key)
    {
        try
        {
            if (!_store!.PendingDeletion().Contains(key)) return false;
            _writeCleanupFailed = true;
            _report(_execution, $"artifact_cleanup_failed:{key.ArtifactId}");
            return true;
        }
        catch (Exception ex)
        {
            _report(_execution, "artifact_cleanup_failed:" + ex.GetType().Name);
            return false;
        }
    }

    public async ValueTask<Result<Stream>> OpenReadAsync(ArtifactReference reference, CancellationToken token = default)
    {
        if (_closed || _store == null) return Denied<Stream>();
        await _operations.WaitAsync(token);
        try
        {
            _stop.ThrowIfCancellationRequested();
            if (_closed || reference == null || !_authorized.TryGetValue(reference.ArtifactId, out var allowed) ||
                reference != allowed) return Denied<Stream>();
            Result<Stream> opened;
            try { opened = _store.OpenRead(new(_execution, reference.ArtifactId)); }
            catch (Exception ex)
            {
                _report(_execution, "artifact_read_failed:" + ex.GetType().Name);
                return Error<Stream>("artifact_read_failed");
            }
            if (opened.IsFailure) return Result<Stream>.Failure(opened.Errors, 1, FailureStage.HandlerExecution);
            _readers.Add(opened.Value);
            return opened;
        }
        finally { _operations.Release(); }
    }

    internal async Task CloseAsync(Action<ExecutionFailure> capture)
    {
        _closed = true;
        await _operations.WaitAsync();
        try
        {
            foreach (var stream in _readers)
            {
                try { await stream.DisposeAsync(); }
                catch (Exception) { capture(new("artifact_cleanup_failed", "Reader disposal failed.", FailureStage.HandlerCleanup)); }
            }
            _readers.Clear();
        }
        finally { _operations.Release(); }
    }

    internal ExecutionFailure? Select(JsonValues outputs)
    {
        foreach (var (_, value) in outputs.Entries.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (!ArtifactReference.IsReserved(value)) continue;
            if (!ArtifactReference.TryParse(value, out var id))
                return new("artifact_reference_invalid", "Malformed artifact reference.", FailureStage.OutputValidation);
            if (_authorized.ContainsKey(id)) continue;
            if (!_staged.ContainsKey(id)) return new("artifact_access_denied", "Cannot forward this artifact.", FailureStage.OutputValidation);
            _selected.Add(id);
        }
        return null;
    }

    internal ExecutionFailure? Commit(Dictionary<Guid, ArtifactReference> catalogue)
    {
        foreach (var id in _selected)
        {
            try
            {
                if (_store!.Commit(new(_execution, id)).IsSuccess) continue;
            }
            catch (Exception ex) { _report(_execution, "artifact_commit_failed:" + ex.GetType().Name); }
            return new("artifact_commit_failed", "Artifact finalization failed.", FailureStage.OutputPublication);
        }
        // Install before the volatile snapshot write. No other task can run during publication.
        foreach (var id in _selected) catalogue.Add(id, _staged[id]);
        return null;
    }

    internal void Complete(bool success, Dictionary<Guid, ArtifactReference> catalogue, Action<ExecutionFailure>? capture = null)
    {
        if (_writeCleanupFailed) capture?.Invoke(new("artifact_cleanup_failed", "Temporary file cleanup failed.", FailureStage.HandlerExecution));
        foreach (var id in _staged.Keys)
        {
            if (success && _selected.Contains(id)) continue;
            catalogue.Remove(id);
            if (!_retention!.Delete(new(_execution, id), success ? FailureStage.RetentionCleanup : FailureStage.HandlerCleanup))
                capture?.Invoke(new("artifact_cleanup_failed", "Artifact rollback failed.", FailureStage.HandlerCleanup));
        }
        _staged.Clear();
    }
}
