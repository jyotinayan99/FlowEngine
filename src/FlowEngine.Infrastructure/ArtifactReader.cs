namespace FlowEngine.Infrastructure;

// Keep FileStream.Name and filesystem diagnostics behind the provider boundary.
internal sealed class ArtifactReader(FileStream file, Action release) : Stream
{
    private int _closed;
    public override bool CanRead => file.CanRead;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override int Read(byte[] buffer, int offset, int count)
    {
        try { return file.Read(buffer, offset, count); }
        catch (IOException) { throw new IOException("artifact_read_failed"); }
    }
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        try { return await file.ReadAsync(buffer, cancellationToken); }
        catch (IOException) { throw new IOException("artifact_read_failed"); }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && Interlocked.Exchange(ref _closed, 1) == 0)
        {
            try { file.Dispose(); }
            finally { release(); }
        }
        base.Dispose(disposing);
    }
}
