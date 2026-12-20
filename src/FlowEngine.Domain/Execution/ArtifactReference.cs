using Newtonsoft.Json.Linq;

namespace FlowEngine.Domain.Execution;

public sealed record ArtifactReference
{
    internal ArtifactReference(Guid artifactId, Guid executionId, string producerTaskId, Guid producerAttemptId,
        ArtifactMetadata metadata, long sizeInBytes, DateTimeOffset createdAt)
    {
        if (artifactId.Version != 7 || executionId.Version != 7 || producerAttemptId.Version != 7 ||
            sizeInBytes < 0 || createdAt.Offset != TimeSpan.Zero || !Validation.IdentifierValidator.IsValid(producerTaskId))
            throw new ArgumentException("Invalid artifact identity.");
        ArtifactId = artifactId;
        ExecutionId = executionId;
        ProducerTaskId = producerTaskId;
        ProducerAttemptId = producerAttemptId;
        Metadata = metadata;
        SizeInBytes = sizeInBytes;
        CreatedAt = createdAt;
    }

    public Guid ArtifactId { get; }
    public Guid ExecutionId { get; }
    public string ProducerTaskId { get; }
    public Guid ProducerAttemptId { get; }
    public ArtifactMetadata Metadata { get; }
    public string ContentType => Metadata.ContentType;
    public long SizeInBytes { get; }
    public DateTimeOffset CreatedAt { get; }

    private const string _kind = "flowengine.artifact";
    public JObject ToJson() => new() { ["kind"] = _kind, ["artifactId"] = ArtifactId.ToString("D") };
    public static bool IsReserved(JToken token) => token is JObject obj &&
        obj["kind"] is JValue { Value: _kind };

    public static bool TryParse(JToken token, out Guid id)
    {
        id = default;
        return IsReserved(token) && token is JObject { Count: 2 } obj &&
            obj["artifactId"] is JValue { Value: string text } && text.Length == 36 &&
            Guid.TryParseExact(text, "D", out id) && id.Version == 7;
    }
}
