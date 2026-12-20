using FlowEngine.Application.Execution;

namespace FlowEngine.Infrastructure;

// Only canonical pairs of generated UUIDs in this flat namespace are managed.
internal sealed class ArtifactRoot(string root) : IDisposable
{
    private const string _marker = ".flowengine-store";
    private static ReadOnlySpan<byte> Signature => "FlowEngine artifacts v1"u8;
    private FileStream? _ownership;
    private readonly DirectoryInfo _directory = new(root);

    internal void Acquire()
    {
        if (_directory.Parent == null) throw new InvalidOperationException();
        CheckParents();
        _directory.Create();
        CheckParents();
        var marker = Path.Combine(_directory.FullName, _marker);
        if (!File.Exists(marker))
        {
            if (_directory.EnumerateFileSystemInfos().Any()) throw new InvalidOperationException();
            _ownership = new(marker, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            _ownership.Write(Signature);
            _ownership.Flush();
        }
        else
        {
            RejectLink(marker);
            _ownership = new(marker, FileMode.Open, FileAccess.Read, FileShare.None);
            Span<byte> bytes = stackalloc byte[Signature.Length];
            _ownership.ReadExactly(bytes);
            if (_ownership.Length != bytes.Length || !bytes.SequenceEqual(Signature)) throw new InvalidOperationException();
        }
    }

    private void CheckParents()
    {
        for (var dir = _directory; dir != null; dir = dir.Parent)
            RejectLink(dir.FullName);
    }

    private static void RejectLink(string path)
    {
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException();
        }
        catch (FileNotFoundException) { /* A new managed path. */ }
        catch (DirectoryNotFoundException) { /* Parent creation is pending. */ }
    }

    internal string FileName(ArtifactKey key, bool committed)
    {
        if (_ownership == null || key.ExecutionId.Version != 7 || key.ArtifactId.Version != 7)
            throw new InvalidOperationException();
        CheckParents();
        var name = $"{key.ExecutionId:N}.{key.ArtifactId:N}." + (committed ? "artifact" : "staging");
        var path = Path.GetFullPath(name, _directory.FullName);
        if (Path.GetDirectoryName(path) != Path.TrimEndingDirectorySeparator(_directory.FullName)) throw new IOException();
        RejectLink(path);
        return path;
    }

    internal IEnumerable<string> Abandoned()
    {
        foreach (var entry in _directory.EnumerateFileSystemInfos())
        {
            RejectLink(entry.FullName);
            var parts = entry.Name.Split('.');
            if (parts.Length == 3 && parts[2] is "artifact" or "staging" &&
                Guid.TryParseExact(parts[0], "N", out var run) && run.Version == 7 &&
                Guid.TryParseExact(parts[1], "N", out var id) && id.Version == 7 &&
                FileName(new(run, id), parts[2] == "artifact") == entry.FullName)
                yield return entry.FullName;
        }
    }

    public void Dispose()
    {
        _ownership?.Dispose();
        _ownership = null;
    }
}
