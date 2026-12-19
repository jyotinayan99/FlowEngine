using System.Collections.Immutable;
using FlowEngine.Domain.Validation;
using Newtonsoft.Json.Linq;
using static FlowEngine.Domain.Validation.ValidationErrorCodes;
using static FlowEngine.Domain.Validation.ValidationUtilities;

namespace FlowEngine.Domain.Workflows;

public abstract class InputBinding
{
    private protected InputBinding() { }
}

public sealed class LiteralBinding : InputBinding
{
    private LiteralBinding(JToken value) => _value = value.DeepClone();
    private readonly JToken _value;
    public JToken Value => _value.DeepClone();

    public static Result<InputBinding> Create(JToken? value) =>
        value is null
            ? Result<InputBinding>.Failure(new ValidationError(BindingInvalid, "Literal value is required.", "/value"))
            : Result<InputBinding>.Success(new LiteralBinding(value));
}

public sealed class ParameterBinding : InputBinding
{
    private ParameterBinding(string name) => Name = name;
    public string Name { get; }

    public static Result<InputBinding> Create(string? name) =>
        IdentifierValidator.IsValid(name)
            ? Result<InputBinding>.Success(new ParameterBinding(name!))
            : Result<InputBinding>.Failure(new ValidationError(BindingInvalid, "Invalid parameter identifier.", "/name"));
}

public sealed class TaskOutputBinding : InputBinding
{
    private TaskOutputBinding(string taskId, string outputName) => (TaskId, OutputName) = (taskId, outputName);
    public string TaskId { get; }
    public string OutputName { get; }

    public static Result<InputBinding> Create(string? taskId, string? outputName)
    {
        var errors = new ValidationErrors(2);
        if (!IdentifierValidator.IsValid(taskId))
            errors.Add(BindingInvalid, "Invalid producer identifier.", "/taskId");
        if (!IdentifierValidator.IsValid(outputName))
            errors.Add(BindingInvalid, "Invalid output identifier.", "/outputName");
        return errors.Any ? errors.Failure<InputBinding>()
            : Result<InputBinding>.Success(new TaskOutputBinding(taskId!, outputName!));
    }
}
