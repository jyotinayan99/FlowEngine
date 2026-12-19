using System.Collections.Immutable;
using FlowEngine.Domain.Validation;
using static FlowEngine.Domain.Validation.ValidationErrorCodes;
using static FlowEngine.Domain.Validation.ValidationUtilities;

namespace FlowEngine.Domain.Workflows;

public sealed class WorkflowDefinition
{
    private WorkflowDefinition() { }

    public string Id { get; private init; } = null!;
    public string Name { get; private init; } = null!;
    public string? Description { get; private init; }
    public int Version { get; private init; }
    public ImmutableDictionary<string, WorkflowParameterDefinition> Parameters { get; private init; } = null!;
    public ImmutableArray<WorkflowTask> Tasks { get; private init; }

    public static Result<WorkflowDefinition> Create(string? id, string? name, int version,
        ImmutableArray<WorkflowTask> tasks, IReadOnlyDictionary<string, WorkflowParameterDefinition>? parameters,
        string? description = null, int maxErrors = int.MaxValue, CancellationToken cancellationToken = default)
    {
        var errors = new ValidationErrors(maxErrors);
        ValidateFields(id, name, version, description, errors);
        var definitions = parameters?.ToImmutableDictionary(StringComparer.Ordinal);
        if (definitions is null)
            errors.Add(ParameterInvalid, "Expected a parameter object.", "/parameters");
        else
        {
            foreach (var (key, parameter) in definitions.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                if (!IdentifierValidator.IsValid(key) || parameter is null)
                    errors.Add(ParameterInvalid, "Invalid parameter name or definition.", JsonPointer("parameters", key));
        }
        if (tasks.IsDefaultOrEmpty)
            errors.Add(WorkflowTasksRequired, "At least one task is required.", "/tasks");
        else
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < tasks.Length && !errors.Overflow; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (tasks[i] is null)
                    errors.Add(WorkflowTasksRequired, "Task is required.", $"/tasks/{i}");
                else if (!ids.Add(tasks[i].Id))
                    errors.Add(TaskIdDuplicate, "Duplicate task identifier.", $"/tasks/{i}/id");
            }
        }
        return errors.Any ? errors.Failure<WorkflowDefinition>() : Result<WorkflowDefinition>.Success(new()
        {
            Id = id!,
            Name = name!,
            Version = version,
            Description = description,
            Tasks = tasks,
            Parameters = definitions!
        });
    }

    public static void ValidateFields(string? id, string? name, int version, string? description, ValidationErrors errors)
    {
        if (!IdentifierValidator.IsValid(id))
            errors.Add(string.IsNullOrWhiteSpace(id) ? WorkflowIdRequired : WorkflowIdInvalid, "Invalid workflow identifier.", "/id");
        if (!IsValidName(name))
            errors.Add(WorkflowNameInvalid, "Provide a nonblank workflow name up to 256 characters.", "/name");
        if (!IsValidDescription(description))
            errors.Add(DescriptionInvalid, "Description exceeds 4096 characters.", "/description");
        if (version <= 0)
            errors.Add(WorkflowVersionInvalid, "Version must be positive.", "/version");
    }
}
