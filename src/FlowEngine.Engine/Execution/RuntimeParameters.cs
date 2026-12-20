using FlowEngine.Application.Execution;
using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Validation;
using FlowEngine.Domain.Workflows;
using Newtonsoft.Json.Linq;

namespace FlowEngine.Engine.Execution;

internal static class RuntimeParameters
{
    internal static Result<JsonValues> Resolve(WorkflowExecutionRequest request, ExecutionOptions options,
        int maxErrors, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var supplied = request.Parameters.Entries;
        var definitions = request.Definition.Parameters;
        Dictionary<string, JToken> values = new(StringComparer.Ordinal);
        List<ValidationError> errors = [];
        foreach (var name in definitions.Keys.Union(supplied.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            var path = ValidationUtilities.JsonPointer("parameters", name);
            if (!definitions.TryGetValue(name, out var parameter))
                errors.Add(new("parameter_unknown", "Unknown parameter.", path));
            else if (!supplied.TryGetValue(name, out var value) && (value = parameter.Default) == null)
            {
                if (parameter.Required) errors.Add(new("parameter_required", "Required parameter missing.", path));
            }
            else if (value.Type == JTokenType.Null)
                errors.Add(new("parameter_null_not_allowed", "Parameter cannot be null.", path));
            else if (!WorkflowParameterDefinition.Matches(parameter.Type, value))
                errors.Add(new("parameter_type_mismatch", "Parameter type mismatch.", path));
            else values.Add(name, value);
            if (errors.Count > maxErrors) break;
        }
        // Without defaults both budgets measure the same collection on successful submission.
        if (errors.Count <= maxErrors && (!Payload.TryMeasure(supplied, options.MaxRuntimeParameterBytes, options.MaxRuntimeJsonDepth, token, out _) ||
            values.Count > supplied.Count && !Payload.TryMeasure(values, options.MaxRuntimeParameterBytes, options.MaxRuntimeJsonDepth, token, out _)))
            errors.Add(new("runtime_parameter_limit_exceeded", "Invalid or oversized parameters.", "/parameters"));
        if (errors.Count > 0) return Result<JsonValues>.Failure(errors, maxErrors, FailureStage.Submission);
        return Result<JsonValues>.Success(values.Count == supplied.Count ? request.Parameters : new(values));
    }
}
