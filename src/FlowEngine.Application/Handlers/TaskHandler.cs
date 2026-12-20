using FlowEngine.Domain.Execution;
using Newtonsoft.Json;

namespace FlowEngine.Application.Execution;

public abstract class TaskHandler<TConfiguration> : ITaskHandler where TConfiguration : class
{
    public Task<TaskExecutionResult> ExecuteAsync(TaskExecutionContext context, CancellationToken cancellationToken)
    {
        TConfiguration? configuration;
        try
        {
            configuration = context.Configuration.ToObject<TConfiguration>(JsonSerializer.Create(new JsonSerializerSettings
            { DateParseHandling = DateParseHandling.None, MissingMemberHandling = MissingMemberHandling.Error }));
        }
        catch (Exception ex) when (ex is JsonException or FormatException or OverflowException or ArgumentException)
        {
            configuration = null;
        }
        if (configuration == null || !IsValid(configuration))
            return Task.FromResult(TaskExecutionResult.Fail("invalid_configuration", "Task configuration is invalid.", FailureCategory.Configuration, FailureRecoverability.RequiresIntervention));
        return ExecuteAsync(configuration, context, cancellationToken);
    }
    protected virtual bool IsValid(TConfiguration configuration) => true;
    protected abstract Task<TaskExecutionResult> ExecuteAsync(TConfiguration configuration, TaskExecutionContext context, CancellationToken cancellationToken);
}
