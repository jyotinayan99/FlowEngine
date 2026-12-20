using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Validation;

namespace FlowEngine.Application.Execution;

public interface ITaskArtifacts
{
    Task<Result<ArtifactReference>> CreateAsync(Stream content, ArtifactMetadata metadata, CancellationToken token = default);
    Result<ArtifactReference> Resolve(Guid artifactId);
    ValueTask<Result<Stream>> OpenReadAsync(ArtifactReference reference, CancellationToken token = default);
}
