using FlowEngine.Domain.Validation;

namespace FlowEngine.Domain.Execution;

public sealed record ArtifactMetadata
{
    private ArtifactMetadata(string contentType, string? name) => (ContentType, Name) = (contentType, name);
    public string ContentType { get; }
    public string? Name { get; }

    public static Result<ArtifactMetadata> Create(string contentType, string? name = null) =>
        ValidationUtilities.IsValidName(contentType) && !contentType.Any(char.IsControl) &&
        (name == null || ValidationUtilities.IsValidName(name) && !name.Any(char.IsControl))
            ? Result<ArtifactMetadata>.Success(new(contentType, name))
            : Result<ArtifactMetadata>.Failure(new ValidationError("artifact_reference_invalid", "Invalid artifact metadata.", "/metadata"));
}
