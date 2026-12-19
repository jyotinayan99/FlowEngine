namespace FlowEngine.Application.Execution;

public interface ITaskHandler
{
    Task<TaskExecutionResult> ExecuteAsync(TaskExecutionContext context, CancellationToken cancellationToken);
}
