using FlowEngine.Domain.Workflows;

namespace FlowEngine.Application.Execution;

public sealed class ExecutionOptions
{
    public int MaxConcurrentWorkflows { get; init; } = 3;
    public int MaxQueuedWorkflows { get; init; } = 100;
    public long MaxRuntimeParameterBytes { get; init; } = 8388608;
    public long MaxTaskInputBytes { get; init; } = 8388608;
    public long MaxTaskOutputBytes { get; init; } = 4194304;
    public long MaxExecutionOutputBytes { get; init; } = 67108864;
    public int MaxOutputsPerTask { get; init; } = 128;
    public int MaxRuntimeJsonDepth { get; init; } = 64;
    public int MaxRelatedFailures { get; init; } = 16;
    public int MaxFailureCodeLength { get; init; } = 128;
    public int MaxFailureMessageLength { get; init; } = 2048;
    public int MaxDependencyFailureDetails { get; init; } = 100;
    public bool IsValid => MaxRelatedFailures > 0 && MaxFailureCodeLength > 0 && MaxFailureMessageLength > 0 &&
        MaxDependencyFailureDetails > 0 && MaxRuntimeParameterBytes > 0 && MaxTaskInputBytes > 0 && MaxTaskOutputBytes > 0 &&
        MaxExecutionOutputBytes > 0 && MaxOutputsPerTask > 0 && MaxRuntimeJsonDepth > 0 &&
        MaxConcurrentWorkflows > 0 && MaxQueuedWorkflows > 0;
}
