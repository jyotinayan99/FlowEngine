namespace FlowEngine.Application.Execution;

public sealed class ArtifactOptions
{
    public string Root { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
        Environment.SpecialFolderOption.DoNotVerify),
        "FlowEngine", "artifacts");
    public long MaxArtifactBytes { get; init; } = 536870912;
    public long MaxExecutionArtifactBytes { get; init; } = 2147483648;
    public long MaxTotalArtifactBytes { get; init; } = 10737418240;
    public int MaxArtifactsPerExecution { get; init; } = 128;
    public int TransferBufferBytes { get; init; } = 65536;
    public TimeSpan CompletedArtifactTtl { get; init; } = TimeSpan.FromMinutes(60);
    public int MaxCompletedArtifactExecutions { get; init; } = 100;
    public TimeSpan CleanupInterval { get; init; } = TimeSpan.FromSeconds(60);
    public bool IsValid => CompletedArtifactTtl > TimeSpan.Zero && MaxCompletedArtifactExecutions > 0 &&
        CleanupInterval.TotalMilliseconds is >= 1 and <= 4294967294 &&
        !string.IsNullOrWhiteSpace(Root) && Path.IsPathFullyQualified(Root) && MaxArtifactBytes > 0 && MaxExecutionArtifactBytes > 0 &&
        MaxTotalArtifactBytes > 0 && MaxArtifactsPerExecution > 0 && TransferBufferBytes > 0;
}
