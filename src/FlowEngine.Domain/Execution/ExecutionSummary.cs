namespace FlowEngine.Domain.Execution;

public sealed class ExecutionSummary
{
    private readonly int[] _counts = new int[Enum.GetValues<TaskExecutionStatus>().Length];
    internal ExecutionSummary(IEnumerable<TaskExecution> tasks)
    {
        foreach (var task in tasks) _counts[(int)task.Status]++;
    }

    public int Total => _counts.Sum();
    public int Pending => _counts[(int)TaskExecutionStatus.Pending];
    public int Ready => _counts[(int)TaskExecutionStatus.Ready];
    public int Running => _counts[(int)TaskExecutionStatus.Running];
    public int Succeeded => _counts[(int)TaskExecutionStatus.Succeeded];
    public int Failed => _counts[(int)TaskExecutionStatus.Failed];
    public int Blocked => _counts[(int)TaskExecutionStatus.Blocked];
    public int Cancelled => _counts[(int)TaskExecutionStatus.Cancelled];
}
