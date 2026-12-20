using System.Collections.Immutable;
using FlowEngine.Domain.Validation;
using Newtonsoft.Json.Linq;
using static FlowEngine.Domain.Validation.ValidationErrorCodes;
using static FlowEngine.Domain.Validation.ValidationUtilities;

namespace FlowEngine.Domain.Workflows;

public enum WorkflowParameterType { String, Integer, Number, Boolean, Object, Array }

public sealed class WorkflowParameterDefinition
{
    private WorkflowParameterDefinition(WorkflowParameterType type, bool required, JToken? value)
    {
        Type = type;
        Required = required;
        _default = value?.DeepClone();
    }

    public WorkflowParameterType Type { get; }
    public bool Required { get; }
    private readonly JToken? _default;
    public JToken? Default => _default?.DeepClone();

    public static Result<WorkflowParameterDefinition> Create(WorkflowParameterType type, bool required = false, JToken? value = null)
    {
        var errors = new ValidationErrors(3);
        if (!Enum.IsDefined(type))
            errors.Add(ParameterTypeUnsupported, "Unsupported parameter type.", "/type");
        if (value is not null)
        {
            if (required)
                errors.Add(ParameterDefaultForbidden, "Required parameters cannot specify a default.", "/default");
            if (Enum.IsDefined(type) && !Matches(type, value))
                errors.Add(ParameterDefaultTypeMismatch, "Default must match the parameter type.", "/default");
        }

        return errors.Any ? errors.Failure<WorkflowParameterDefinition>()
            : Result<WorkflowParameterDefinition>.Success(new(type, required, value));
    }

    internal static bool Matches(WorkflowParameterType type, JToken value) => type switch
    {
        WorkflowParameterType.String => value is JValue { Type: JTokenType.String },
        WorkflowParameterType.Integer => value is JValue integer
            && integer.Type is JTokenType.Integer
            && long.TryParse(integer.Value?.ToString(), out _),
        WorkflowParameterType.Number => value is JValue number
            && number.Type is JTokenType.Integer or JTokenType.Float
            && double.TryParse(Convert.ToString(number.Value, System.Globalization.CultureInfo.InvariantCulture),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out var parsed)
            && double.IsFinite(parsed),
        WorkflowParameterType.Boolean => value is JValue boolean
            && boolean.Type is JTokenType.Boolean,
        WorkflowParameterType.Object => value is JObject,
        WorkflowParameterType.Array => value is JArray,
        _ => false
    };
}
