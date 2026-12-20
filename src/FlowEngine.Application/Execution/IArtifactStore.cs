using FlowEngine.Domain.Validation;

namespace FlowEngine.Application.Execution;

public readonly record struct ArtifactKey(Guid ExecutionId, Guid ArtifactId);

public interface IArtifactStore : IDisposable
{
    void Initialize();
    Task<Result<long>> StageAsync(ArtifactKey key, Stream content, CancellationToken token);
    Result<Stream> OpenRead(ArtifactKey key);
    Result<bool> Commit(ArtifactKey key);
    Result<bool> Delete(ArtifactKey key);
    IReadOnlyList<ArtifactKey> PendingDeletion();
}
