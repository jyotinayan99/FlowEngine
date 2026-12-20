using FlowEngine.Application.Execution;
using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Validation;
using FlowEngine.Domain.Workflows;
using Newtonsoft.Json.Linq;

namespace FlowEngine.Engine.Execution;

public sealed class RuntimeInputs : IRuntimeInputs
{
    public Result<JsonValues> Resolve(WorkflowTask task, JsonValues parameters, ITaskOutputs outputs,
        ExecutionOptions options, int maxErrors, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Dictionary<string, JToken> values = new(StringComparer.Ordinal);
        List<ValidationError> errors = [];
        foreach (var (name, binding) in task.Inputs.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            void Missing(string code, string source)
            {
                if (errors.Count <= maxErrors)
                    errors.Add(new(code, $"Input {name} requires {source}.", $"/tasks/{task.Id}/inputs/{name}"));
            }
            switch (binding)
            {
                case LiteralBinding literal:
                    values.Add(name, literal.Value);
                    break;
                case ParameterBinding parameter:
                    if (parameters.Entries.TryGetValue(parameter.Name, out var value)) values.Add(name, value);
                    else Missing("parameter_value_missing", $"parameter {parameter.Name}");
                    break;
                case TaskOutputBinding output:
                    var source = $"output {output.TaskId}.{output.OutputName}";
                    if (!outputs.TryGetOutputs(output.TaskId, out var group)) Missing("task_output_unavailable", source);
                    else if (!group!.Entries.TryGetValue(output.OutputName, out var item)) Missing("task_output_missing", source);
                    else values.Add(name, item);
                    break;
                default: throw new InvalidOperationException();
            }
        }
        if (errors.Count > 0) return Result<JsonValues>.Failure(errors, maxErrors, FailureStage.InputResolution);
        if (!Payload.TryMeasure(values, options.MaxTaskInputBytes, options.MaxRuntimeJsonDepth, token, out _))
            return Result<JsonValues>.Failure([new ValidationError("task_input_limit_exceeded", "Invalid or oversized inputs.", $"/tasks/{task.Id}/inputs")], maxErrors, FailureStage.InputResolution);
        var result = values.Count == 0 ? JsonValues.Empty : new JsonValues(values);
        token.ThrowIfCancellationRequested();
        return Result<JsonValues>.Success(result);
    }
}
