namespace FlowEngine.Application.Workflows;

public sealed class WorkflowLimits
{
    public int MaxTasks { get; init; } = 10000;
    public int MaxEdges { get; init; } = 100000;
    public int MaxParameters { get; init; } = 256;
    public int MaxInputsPerTask { get; init; } = 128;
    public int MaxValidationErrors { get; init; } = 100;

    public bool IsValid => MaxTasks > 0 && MaxEdges > 0 && MaxParameters > 0 && MaxInputsPerTask > 0 && MaxValidationErrors > 0;
}
