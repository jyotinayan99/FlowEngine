using System.Collections.Immutable;
using FlowEngine.Domain.Validation;
using Newtonsoft.Json.Linq;
using static FlowEngine.Domain.Validation.ValidationErrorCodes;
using static FlowEngine.Domain.Validation.ValidationUtilities;

namespace FlowEngine.Domain.Workflows;

public enum TriggerRule { AllSucceeded, AllCompleted }

public sealed class WorkflowTask
{
    private WorkflowTask() { }

    public string Id { get; private init; } = null!;
    public string Name { get; private init; } = null!;
    public string? Description { get; private init; }
    public string Type { get; private init; } = null!;
    public ImmutableArray<string> DependsOn { get; private init; }
    private JToken _configuration = null!;
    public JToken Configuration => _configuration.DeepClone();
    public TriggerRule TriggerRule { get; private init; }
    public ImmutableDictionary<string, InputBinding> Inputs { get; private init; } = null!;

    public static Result<WorkflowTask> Create(string? id, string? name, string? type,
        ImmutableArray<string> dependsOn, JToken? configuration, IReadOnlyDictionary<string, InputBinding>? inputs,
        TriggerRule triggerRule = TriggerRule.AllSucceeded, string? description = null,
        int maxErrors = int.MaxValue, CancellationToken cancellationToken = default)
    {
        var errors = new ValidationErrors(maxErrors);
        if (!IdentifierValidator.IsValid(id))
            errors.Add(string.IsNullOrWhiteSpace(id) ? TaskIdRequired : TaskIdInvalid, "Invalid task identifier.", "/id");
        if (!IsValidName(name))
            errors.Add(TaskNameInvalid, "Provide a nonblank task name up to 256 characters.", "/name");
        if (!IsValidDescription(description))
            errors.Add(DescriptionInvalid, "Description exceeds 4096 characters.", "/description");
        if (!IdentifierValidator.IsValidTaskType(type))
            errors.Add(string.IsNullOrWhiteSpace(type) ? TaskTypeRequired : TaskTypeInvalid, "Expected a namespaced task type.", "/type");
        if (configuration is not JObject)
            errors.Add(TaskConfigurationInvalid, "Configuration must be an object.", "/configuration");
        if (!Enum.IsDefined(triggerRule))
            errors.Add(TriggerRuleUnsupported, "Unsupported trigger rule.", "/triggerRule");

        if (dependsOn.IsDefault)
            errors.Add(DependencyInvalid, "Expected a dependency array.", "/dependsOn");
        else
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < dependsOn.Length && !errors.Overflow; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var dependency = dependsOn[i];
                if (!IdentifierValidator.IsValid(dependency))
                    errors.Add(DependencyInvalid, "Invalid dependency identifier.", $"/dependsOn/{i}");
                else if (!seen.Add(dependency))
                    errors.Add(DependencyDuplicate, "Duplicate dependency.", $"/dependsOn/{i}");
                else if (dependency == id)
                    errors.Add(DependencySelfReference, "Task cannot depend on itself.", $"/dependsOn/{i}");
            }
        }

        var bindings = inputs?.ToImmutableDictionary(StringComparer.Ordinal);
        if (bindings is null)
            errors.Add(InputInvalid, "Expected an input object.", "/inputs");
        else
        {
            foreach (var (key, binding) in bindings.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                if (!IdentifierValidator.IsValid(key) || binding is null)
                    errors.Add(InputInvalid, "Invalid input name or binding.", JsonPointer("inputs", key));
                else if (binding is TaskOutputBinding output && output.TaskId == id)
                    errors.Add(DependencySelfReference, "Task cannot consume its own output.", JsonPointer("inputs", key, "taskId"));
            }
        }

        return errors.Any ? errors.Failure<WorkflowTask>() : Result<WorkflowTask>.Success(new()
        {
            Id = id!,
            Name = name!,
            Type = type!,
            Description = description,
            TriggerRule = triggerRule,
            DependsOn = dependsOn,
            _configuration = configuration!.DeepClone(),
            Inputs = bindings!
        });
    }
}
