using FlowEngine.Application.Execution;
using FlowEngine.Infrastructure;

namespace FlowEngine.IntegrationTests;

public sealed class ArtifactStoreTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
    public void Dispose() => _root.Delete(true);

    private FileSystemArtifactStore Store(int file = 4, int run = 6, int total = 8, int count = 3) =>
        new(new()
        {
            Root = _root.FullName,
            TransferBufferBytes = 2,
            MaxArtifactBytes = file,
            MaxExecutionArtifactBytes = run,
            MaxTotalArtifactBytes = total,
            MaxArtifactsPerExecution = count
        });
    private static ArtifactKey Key(Guid? execution = null) => new(execution ?? Guid.CreateVersion7(), Guid.CreateVersion7());

    [Fact]
    public async Task OwnershipAndRestart()
    {
        var other = Path.Combine(_root.FullName, "user.txt");
        File.WriteAllText(other, "keep");
        using var first = Store();
        Assert.Throws<InvalidOperationException>(first.Initialize);
        Assert.Equal("keep", File.ReadAllText(other));
        File.Delete(other);
        first.Initialize();
        using var second = Store();
        Assert.Throws<InvalidOperationException>(second.Initialize);
        File.WriteAllText(other, "keep");
        var key = Key();
        Assert.True((await first.StageAsync(key, new MemoryStream([1]), default)).IsSuccess);
        Assert.True(first.Commit(key).IsSuccess);
        Assert.True((await first.StageAsync(Key(), Stream.Null, default)).IsSuccess);
        first.Dispose();
        second.Initialize();
        Assert.Equal("keep", File.ReadAllText(other));
        Assert.Empty(_root.GetFiles("*.artifact"));
        Assert.Empty(_root.GetFiles("*.staging"));
        second.Dispose();
        File.WriteAllText(Path.Combine(_root.FullName, ".flowengine-store"), "invalid");
        Assert.Throws<InvalidOperationException>(first.Initialize);
        Assert.Throws<InvalidOperationException>(second.Initialize);
    }

    [Fact]
    public async Task LimitsIncludeLeasedAndPendingFiles()
    {
        using var store = Store(count: 2);
        store.Initialize();
        var a = Key();
        var b = Key(a.ExecutionId);
        var c = Key();
        async Task Check(ArtifactKey key, int bytes, bool valid)
        {
            using var source = new MemoryStream(new byte[bytes]);
            var result = await store.StageAsync(key, source, default);
            Assert.True(source.CanRead);
            if (valid) Assert.Equal(bytes, result.Value);
            else Assert.Equal("artifact_quota_exceeded", result.Errors.Single().Code);
        }
        await Check(a, 5, false);
        await Check(a, 4, true);
        Assert.True(store.OpenRead(a).IsFailure);
        Assert.True(store.Commit(a).IsSuccess);
        Assert.True(store.Commit(a).IsFailure);
        await Check(b, 3, false);
        await Check(b, 2, true);
        await Check(Key(a.ExecutionId), 0, false);
        await Check(c, 2, true);
        var stream = store.OpenRead(a).Value;
        Assert.True(store.Delete(a).IsFailure);
        Assert.True(store.OpenRead(a).IsFailure);
        Assert.Equal(0, stream.ReadByte());
        await Check(Key(), 1, false);
        await stream.DisposeAsync();
        stream.Dispose();
        Assert.True(store.Delete(a).IsSuccess);
        Assert.True(store.Delete(a).IsSuccess);
        await Check(Key(), 4, true);
        await Check(Key(), 0, true);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WritingReservationsAndRollback(bool cancel)
    {
        using var store = Store(total: 2);
        store.Initialize();
        using var source = new ControlledStream();
        using var stop = new CancellationTokenSource();
        var writing = store.StageAsync(Key(), source, stop.Token);
        await source.Waiting.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("artifact_quota_exceeded", (await store.StageAsync(Key(), new MemoryStream([1]), default)).Errors.Single().Code);
        if (cancel)
        {
            stop.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => writing);
        }
        else
        {
            source.Release.SetResult();
            Assert.Equal("artifact_write_failed", (await writing).Errors.Single().Code);
        }
        Assert.True(source.CanRead);
        Assert.Empty(_root.GetFiles("*.staging"));
        Assert.True((await store.StageAsync(Key(), new MemoryStream([1, 2]), default)).IsSuccess);
    }

    [Fact]
    public void RejectsDirectoryIndirection()
    {
        var path = Path.Combine(_root.FullName, "link");
        var target = _root.CreateSubdirectory("real");
        try { Directory.CreateSymbolicLink(path, target.FullName); }
        catch (IOException) when (OperatingSystem.IsWindows())
        {
            // Junctions work on Windows without the symlink privilege.
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",
                $"/c mklink /J \"{path}\" \"{target.FullName}\"")
            { CreateNoWindow = true })!;
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
        }
        try
        {
            using var store = new FileSystemArtifactStore(new() { Root = Path.Combine(path, "child") });
            Assert.Throws<InvalidOperationException>(store.Initialize);
            Assert.Empty(target.GetFileSystemInfos());
        }
        finally { Directory.Delete(path); }
    }
}

internal sealed class ControlledStream : MemoryStream
{
    public TaskCompletionSource Waiting { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _sent;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (!_sent)
        {
            _sent = true;
            return 2;
        }
        Waiting.TrySetResult();
        await Release.Task.WaitAsync(cancellationToken);
        throw new IOException("private");
    }
}
