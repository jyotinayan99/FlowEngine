using FlowEngine.Application.Execution;
using FlowEngine.Domain.Validation;

namespace FlowEngine.Infrastructure;

public sealed class FileSystemArtifactStore(ArtifactOptions options) : IArtifactStore
{
    private sealed class Usage
    {
        internal long Bytes;
        internal int Count;
    }

    private sealed class Entry
    {
        internal long Bytes;
        internal int Readers;
        internal bool Writing = true;
        internal bool Committed;
        internal bool Deleting;
    }

    private readonly Lock _gate = new();
    private readonly Dictionary<ArtifactKey, Entry> _files = [];
    private readonly Dictionary<Guid, Usage> _usage = [];
    private long _total;
    private ArtifactRoot? _root;

    public void Initialize()
    {
        lock (_gate)
        {
            if (!options.IsValid || _root != null) throw new InvalidOperationException();
            try
            {
                _root = new(options.Root);
                _root.Acquire();
                var abandoned = _root.Abandoned().ToArray();
                foreach (var file in abandoned) File.Delete(file);
            }
            catch (Exception)
            {
                Dispose();
                throw new InvalidOperationException("Cannot acquire or clean managed artifact storage.");
            }
        }
    }

    private static Result<T> Error<T>(string code) => Result<T>.Failure(new ValidationError(code, "Artifact operation failed.", "/artifact"));

    private bool Reserve(ArtifactKey key, Entry entry, int count)
    {
        lock (_gate)
        {
            var run = _usage[key.ExecutionId];
            if (count > options.MaxArtifactBytes - entry.Bytes || count > options.MaxExecutionArtifactBytes - run.Bytes ||
                count > options.MaxTotalArtifactBytes - _total) return false;
            entry.Bytes += count;
            run.Bytes += count;
            _total += count;
            return true;
        }
    }

    public async Task<Result<long>> StageAsync(ArtifactKey key, Stream content, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var entry = new Entry();
        lock (_gate)
        {
            if (_root == null || _files.ContainsKey(key)) return Error<long>("artifact_write_failed");
            if (!_usage.TryGetValue(key.ExecutionId, out var usage)) _usage.Add(key.ExecutionId, usage = new());
            if (usage.Count >= options.MaxArtifactsPerExecution) return Error<long>("artifact_quota_exceeded");
            usage.Count++;
            _files.Add(key, entry);
        }

        bool created = false, staged = false;
        try
        {
            var path = _root.FileName(key, false);
            await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, true))
            {
                created = true;
                var buffer = new byte[options.TransferBufferBytes];
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    int count = await content.ReadAsync(buffer.AsMemory(), token);
                    token.ThrowIfCancellationRequested();
                    if (count == 0) break;
                    if (count < 0 || count > buffer.Length) throw new IOException();
                    if (!Reserve(key, entry, count)) return Error<long>("artifact_quota_exceeded");
                    await file.WriteAsync(buffer.AsMemory(0, count), token);
                }
                await file.FlushAsync(token);
            }
            token.ThrowIfCancellationRequested();
            staged = true;
            return Result<long>.Success(entry.Bytes);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception) { return Error<long>("artifact_write_failed"); }
        finally
        {
            lock (_gate)
            {
                entry.Writing = false;
                if (!created) Release(key, entry);
                else if (!staged) Delete(key);
            }
        }
    }

    public Result<bool> Commit(ArtifactKey key)
    {
        lock (_gate)
        {
            if (!_files.TryGetValue(key, out var entry) || entry.Writing || entry.Committed || entry.Deleting)
                return Error<bool>("artifact_commit_failed");
            try
            {
                File.Move(_root!.FileName(key, false), _root.FileName(key, true), false);
                entry.Committed = true;
                return Result<bool>.Success(true);
            }
            catch (Exception) { return Error<bool>("artifact_commit_failed"); }
        }
    }

    public Result<Stream> OpenRead(ArtifactKey key)
    {
        lock (_gate)
        {
            if (!_files.TryGetValue(key, out var entry) || !entry.Committed || entry.Deleting)
                return Error<Stream>("artifact_not_found");
            try
            {
                var file = new FileStream(_root!.FileName(key, true), FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true);
                entry.Readers++;
                return Result<Stream>.Success(new ArtifactReader(file, () =>
                {
                    lock (_gate) entry.Readers--;
                }));
            }
            catch (FileNotFoundException) { return Error<Stream>("artifact_not_found"); }
            catch (Exception) { return Error<Stream>("artifact_read_failed"); }
        }
    }

    public Result<bool> Delete(ArtifactKey key)
    {
        lock (_gate)
        {
            if (!_files.TryGetValue(key, out var entry)) return Result<bool>.Success(true);
            if (entry.Writing) return Error<bool>("artifact_cleanup_failed");
            entry.Deleting = true;
            if (entry.Readers > 0) return Error<bool>("artifact_cleanup_failed");
            try { File.Delete(_root!.FileName(key, entry.Committed)); }
            catch (Exception) { return Error<bool>("artifact_cleanup_failed"); }
            Release(key, entry);
            return Result<bool>.Success(true);
        }
    }

    private void Release(ArtifactKey key, Entry entry)
    {
        _files.Remove(key);
        _total -= entry.Bytes;
        var usage = _usage[key.ExecutionId];
        usage.Bytes -= entry.Bytes;
        if (--usage.Count == 0) _usage.Remove(key.ExecutionId);
    }

    public IReadOnlyList<ArtifactKey> PendingDeletion()
    {
        lock (_gate) return _files.Where(p => p.Value.Deleting).Select(p => p.Key).ToArray();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_files.Values.Any(e => e.Writing || e.Readers > 0)) throw new InvalidOperationException();
            _root?.Dispose();
            _root = null;
            _files.Clear();
            _usage.Clear();
            _total = 0;
        }
    }
}
