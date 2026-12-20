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
    public static TaskExecutionResult Fail(string code, string message) =>
        Fail(code, message, FailureCategory.HandlerExecution, FailureRecoverability.Unknown);

    public static TaskExecutionResult Fail(string code, string message, FailureCategory category, FailureRecoverability recoverability)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)) ||
            string.IsNullOrWhiteSpace(message))
            return new(new("invalid_result", "Invalid handler failure.", FailureStage.HandlerExecution), null);
        return new(ExecutionFailure.Handler(code, message, category, recoverability), null);
    }
}
