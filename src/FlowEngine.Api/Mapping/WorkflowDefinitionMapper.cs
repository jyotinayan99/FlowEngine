using System.Collections.Immutable;
using FlowEngine.Application.Workflows;
using FlowEngine.Contracts.Workflows;
using FlowEngine.Domain.Validation;
using FlowEngine.Domain.Workflows;
using Newtonsoft.Json.Linq;
using static FlowEngine.Domain.Validation.ValidationErrorCodes;
using static FlowEngine.Domain.Validation.ValidationUtilities;

namespace FlowEngine.Api.Mapping;

public sealed class WorkflowDefinitionMapper(WorkflowLimits limits)
{
    private static readonly JObject _emptyObject = new();

    public Result<WorkflowDefinition> Map(WorkflowDefinitionDto dto, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var errors = new ValidationErrors(limits.MaxValidationErrors);
        if (dto.SchemaVersion != 1)
            errors.Add(SchemaVersionUnsupported, "Expected schema version 1.", "/schemaVersion");
        if (dto.Parameters?.Count > limits.MaxParameters)
            errors.Add(WorkflowLimitExceeded, "Too many parameters.", "/parameters");
        if (dto.Tasks?.Length > limits.MaxTasks)
            errors.Add(WorkflowLimitExceeded, "Too many tasks.", "/tasks");
        else if (dto.Tasks is not null)
        {
            for (int i = 0; i < dto.Tasks.Length && !errors.Overflow; i++)
            {
                token.ThrowIfCancellationRequested();
                if (dto.Tasks[i]?.Inputs?.Count > limits.MaxInputsPerTask)
                    errors.Add(WorkflowLimitExceeded, "Too many inputs.", $"/tasks/{i}/inputs");
            }
        }
        if (errors.Any) return errors.Failure<WorkflowDefinition>();

        WorkflowDefinition.ValidateFields(dto.Id, dto.Name, dto.Version, dto.Description, errors);
        var parameters = new Dictionary<string, WorkflowParameterDefinition>(StringComparer.Ordinal);
        if (dto.Parameters is null)
            errors.Add(ParameterInvalid, "Parameters must be an object.", "/parameters");
        else
        {
            foreach (var (key, parameter) in dto.Parameters)
            {
                token.ThrowIfCancellationRequested();
                if (errors.Overflow) break;
                var path = JsonPointer("parameters", key);
                if (!IdentifierValidator.IsValid(key) || parameter is null)
                    errors.Add(ParameterInvalid, "Invalid parameter name or definition.", path);
                if (parameter is null) continue;
                var type = parameter.Type switch
                {
                    "string" => WorkflowParameterType.String,
                    "integer" => WorkflowParameterType.Integer,
                    "number" => WorkflowParameterType.Number,
                    "boolean" => WorkflowParameterType.Boolean,
                    "object" => WorkflowParameterType.Object,
                    "array" => WorkflowParameterType.Array,
                    _ => (WorkflowParameterType)(-1)
                };
                var result = WorkflowParameterDefinition.Create(type, parameter.Required, parameter.Default);
                if (result.IsSuccess) parameters.Add(key, result.Value);
                else errors.Include(result.Errors, path);
            }
        }

        var tasks = ImmutableArray.CreateBuilder<WorkflowTask>();
        if (dto.Tasks is not { Length: > 0 })
            errors.Add(WorkflowTasksRequired, "Provide at least one task.", "/tasks");
        else
        {
            for (int i = 0; i < dto.Tasks.Length && !errors.Overflow; i++)
            {
                token.ThrowIfCancellationRequested();
                string path = $"/tasks/{i}";
                if (dto.Tasks[i] is not { } task)
                {
                    errors.Add(WorkflowTasksRequired, "Task is required.", path);
                    continue;
                }
                var result = MapTask(task, path, errors, token);
                if (result.IsSuccess) tasks.Add(result.Value);
                else errors.Include(result.Errors, path);
            }
        }

        return errors.Any ? errors.Failure<WorkflowDefinition>()
            : WorkflowDefinition.Create(dto.Id, dto.Name, dto.Version, tasks.ToImmutable(), parameters,
                dto.Description, limits.MaxValidationErrors, token);
    }

    private Result<WorkflowTask> MapTask(WorkflowTaskDto task, string path, ValidationErrors errors, CancellationToken token)
    {
        var inputs = new Dictionary<string, InputBinding>(StringComparer.Ordinal);
        if (task.Inputs is not null)
        {
            foreach (var (key, binding) in task.Inputs)
            {
                token.ThrowIfCancellationRequested();
                if (errors.Overflow) break;
                string inputPath = path + JsonPointer("inputs", key);
                if (binding is null)
                {
                    errors.Add(BindingInvalid, "Input must be a binding.", inputPath);
                    continue;
                }
                var result = MapBinding(binding, inputPath, errors);
                if (result.IsSuccess) inputs.Add(key, result.Value);
                else
                {
                    if (!IdentifierValidator.IsValid(key))
                        errors.Add(InputInvalid, "Invalid input name.", inputPath);
                    errors.Include(result.Errors, inputPath);
                }
            }
        }
        var trigger = task.TriggerRule switch
        {
            "allSucceeded" => TriggerRule.AllSucceeded,
            "allCompleted" => TriggerRule.AllCompleted,
            _ => (TriggerRule)(-1)
        };
        return WorkflowTask.Create(task.Id, task.Name, task.Type,
            task.DependsOn is null ? default : task.DependsOn.ToImmutableArray(),
            task.HasConfiguration
                ? task.Configuration
                : _emptyObject,
            task.Inputs is null ? null : inputs, trigger, task.Description, limits.MaxValidationErrors, token);
    }

    private static Result<InputBinding> MapBinding(InputBindingDto binding, string path, ValidationErrors errors)
    {
        void Forbid(bool present, string name)
        {
            if (present)
                errors.Add(BindingInvalid, "Property is forbidden for this binding source.", path + "/" + name);
        }

        switch (binding.Source)
        {
            case "literal":
                Forbid(binding.HasName(), "name");
                Forbid(binding.HasTaskId(), "taskId");
                Forbid(binding.HasOutputName(), "outputName");
                return LiteralBinding.Create(binding.Value);
            case "parameter":
                Forbid(binding.HasValue, "value");
                Forbid(binding.HasTaskId(), "taskId");
                Forbid(binding.HasOutputName(), "outputName");
                return ParameterBinding.Create(binding.Name);
            case "taskOutput":
                Forbid(binding.HasValue, "value");
                Forbid(binding.HasName(), "name");
                return TaskOutputBinding.Create(binding.TaskId, binding.OutputName);
            default:
                return Result<InputBinding>.Failure(new ValidationError(BindingSourceUnsupported, "Unsupported input source.", "/source"));
        }
    }
}
