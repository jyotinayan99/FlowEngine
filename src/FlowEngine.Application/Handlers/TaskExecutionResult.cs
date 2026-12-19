using FlowEngine.Domain.Execution;
using Newtonsoft.Json.Linq;

namespace FlowEngine.Application.Execution;

public sealed class TaskExecutionResult
{
    private TaskExecutionResult(ExecutionFailure? failure, JsonValues? outputs) => (Failure, Outputs) = (failure, outputs);
    public ExecutionFailure? Failure { get; }
    public JsonValues? Outputs { get; }
    public static TaskExecutionResult Success(IReadOnlyDictionary<string, JToken>? outputs = null) =>
        new(null, new(outputs ?? new Dictionary<string, JToken>()));
    public static TaskExecutionResult Fail(string code, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        return new(new(code, message), null);
    }
}
