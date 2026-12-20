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
    private readonly Guid _execution;
    private readonly Guid _attempt;
    private readonly string _task;
    private readonly TimeProvider _clock;
    private readonly IArtifactStore? _store;
    private readonly CancellationToken _stop;
    private volatile bool _closed;

    internal AttemptArtifacts(Guid execution, Guid attempt, WorkflowTask task, JsonValues inputs,
        IReadOnlyDictionary<Guid, ArtifactReference> published, IArtifactStore? store, TimeProvider clock, CancellationToken stop,
        Action<Guid, string> report)
    {
        _report = report;
        (_execution, _attempt, _task, _clock, _store, _stop) = (execution, attempt, task.Id, clock, store, stop);
        foreach (var (name, binding) in task.Inputs)
        {
            if (binding is TaskOutputBinding && ArtifactReference.TryParse(inputs.Entries[name], out var id) &&
                published.TryGetValue(id, out var reference) && reference.ExecutionId == execution)
                _authorized[id] = reference;
        }
    }

    private static Result<T> Denied<T>() => Result<T>.Failure(new ValidationError("artifact_access_denied",
        "Artifact access denied.", "/artifact"));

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
                return Result<ArtifactReference>.Failure(new ValidationError("artifact_reference_invalid", "Expected content and metadata.", "/artifact"));
            var id = Guid.CreateVersion7();
            var created = _clock.GetUtcNow();
            var key = new ArtifactKey(_execution, id);
            Result<long>? written = null;
            try { written = await _store.StageAsync(key, content, linked.Token); }
            finally
            {
                if (written?.IsSuccess != true && _store.PendingDeletion().Contains(key))
                    _report(_execution, $"artifact_cleanup_failed:{id}");
            }
            if (written.IsFailure) return Result<ArtifactReference>.Failure(written.Errors);
            var reference = new ArtifactReference(id, _execution, _task, _attempt, metadata, written.Value, created);
            _staged.Add(id, reference);
            return Result<ArtifactReference>.Success(reference);
        }
        finally { _operations.Release(); }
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
            var opened = _store.OpenRead(new(_execution, reference.ArtifactId));
            if (opened.IsSuccess) _readers.Add(opened.Value);
            return opened;
        }
        finally { _operations.Release(); }
    }

    internal async Task<ExecutionFailure?> CloseAsync()
    {
        _closed = true;
        await _operations.WaitAsync();
        ExecutionFailure? failure = null;
        try
        {
            foreach (var stream in _readers)
            {
                try { await stream.DisposeAsync(); }
                catch (Exception) { failure = new("artifact_cleanup_failed", "Reader disposal failed."); }
            }
            _readers.Clear();
            return failure;
        }
        finally { _operations.Release(); }
    }

    internal ExecutionFailure? Select(JsonValues outputs)
    {
        foreach (var (_, value) in outputs.Entries.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (!ArtifactReference.IsReserved(value)) continue;
            if (!ArtifactReference.TryParse(value, out var id))
                return new("artifact_reference_invalid", "Malformed artifact reference.");
            if (_authorized.ContainsKey(id)) continue;
            if (!_staged.ContainsKey(id)) return new("artifact_access_denied", "Cannot forward this artifact.");
            _selected.Add(id);
        }
        return null;
    }

    internal ExecutionFailure? Commit(Dictionary<Guid, ArtifactReference> catalogue)
    {
        foreach (var id in _selected)
            if (_store!.Commit(new(_execution, id)).IsFailure)
                return new("artifact_commit_failed", "Artifact finalization failed.");
        // Install before the volatile snapshot write. No other task can run during publication.
        foreach (var id in _selected) catalogue.Add(id, _staged[id]);
        return null;
    }

    internal void Complete(bool success, Dictionary<Guid, ArtifactReference> catalogue)
    {
        foreach (var id in _staged.Keys)
        {
            if (success && _selected.Contains(id)) continue;
            catalogue.Remove(id);
            if (_store!.Delete(new(_execution, id)).IsFailure) _report(_execution, $"artifact_cleanup_failed:{id}");
        }
        _staged.Clear();
    }
}
