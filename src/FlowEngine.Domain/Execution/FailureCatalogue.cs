using FlowEngine.Domain.Validation;

namespace FlowEngine.Domain.Execution;

public static class FailureCatalogue
{
    private static readonly Dictionary<string, (FailureCategory, FailureRecoverability)> _entries = new(StringComparer.Ordinal)
    {
        ["parameter_required"] = (FailureCategory.Validation, FailureRecoverability.RequiresIntervention),
        ["parameter_unknown"] = (FailureCategory.Validation, FailureRecoverability.RequiresIntervention),
        ["parameter_type_mismatch"] = (FailureCategory.Validation, FailureRecoverability.RequiresIntervention),
        ["parameter_null_not_allowed"] = (FailureCategory.Validation, FailureRecoverability.RequiresIntervention),
        ["runtime_parameter_limit_exceeded"] = (FailureCategory.ResourceLimit, FailureRecoverability.RequiresIntervention),
        ["queue_full"] = (FailureCategory.Admission, FailureRecoverability.Transient),
        ["unavailable"] = (FailureCategory.Admission, FailureRecoverability.Unknown),
        ["parameter_value_missing"] = (FailureCategory.InputResolution, FailureRecoverability.RequiresIntervention),
        ["task_output_missing"] = (FailureCategory.InputResolution, FailureRecoverability.Unknown),
        ["task_output_unavailable"] = (FailureCategory.InputResolution, FailureRecoverability.Unknown),
        ["task_input_limit_exceeded"] = (FailureCategory.ResourceLimit, FailureRecoverability.RequiresIntervention),
        ["unknown_handler"] = (FailureCategory.HandlerResolution, FailureRecoverability.RequiresIntervention),
        ["resolution_error"] = (FailureCategory.HandlerResolution, FailureRecoverability.Unknown),
        ["input_error"] = (FailureCategory.InputResolution, FailureRecoverability.Unknown),
        ["handler_error"] = (FailureCategory.HandlerExecution, FailureRecoverability.Unknown),
        ["invalid_result"] = (FailureCategory.OutputValidation, FailureRecoverability.Unknown),
        ["task_output_limit_exceeded"] = (FailureCategory.ResourceLimit, FailureRecoverability.RequiresIntervention),
        ["execution_output_limit_exceeded"] = (FailureCategory.ResourceLimit, FailureRecoverability.RequiresIntervention),
        ["dependency_failed"] = (FailureCategory.Dependency, FailureRecoverability.Unknown),
        ["cleanup_error"] = (FailureCategory.Cleanup, FailureRecoverability.Unknown),
        ["artifact_not_found"] = (FailureCategory.Infrastructure, FailureRecoverability.Unknown),
        ["artifact_access_denied"] = (FailureCategory.Infrastructure, FailureRecoverability.RequiresIntervention),
        ["artifact_reference_invalid"] = (FailureCategory.OutputValidation, FailureRecoverability.RequiresIntervention),
        ["artifact_quota_exceeded"] = (FailureCategory.ResourceLimit, FailureRecoverability.RequiresIntervention),
        ["artifact_write_failed"] = (FailureCategory.Infrastructure, FailureRecoverability.Unknown),
        ["artifact_read_failed"] = (FailureCategory.Infrastructure, FailureRecoverability.Unknown),
        ["artifact_commit_failed"] = (FailureCategory.Infrastructure, FailureRecoverability.Unknown),
        ["artifact_cleanup_failed"] = (FailureCategory.Cleanup, FailureRecoverability.Unknown),
        ["execution_invariant"] = (FailureCategory.EngineInvariant, FailureRecoverability.RequiresIntervention),
        ["execution_finalization_failed"] = (FailureCategory.EngineInvariant, FailureRecoverability.RequiresIntervention),
        ["invalid_configuration"] = (FailureCategory.Configuration, FailureRecoverability.RequiresIntervention),
    };

    public static (FailureCategory Category, FailureRecoverability Recoverability) Lookup(string code) =>
        code switch
        {
            ValidationErrorCodes.WorkflowLimitExceeded or ValidationErrorCodes.RequestTooLarge =>
                (FailureCategory.ResourceLimit, FailureRecoverability.RequiresIntervention),
            ValidationErrorCodes.InternalError => (FailureCategory.Infrastructure, FailureRecoverability.Unknown),
            ValidationErrorCodes.WorkflowIdRequired or
            ValidationErrorCodes.WorkflowIdInvalid or
            ValidationErrorCodes.WorkflowVersionInvalid or
            ValidationErrorCodes.WorkflowTasksRequired or
            ValidationErrorCodes.TaskIdRequired or
            ValidationErrorCodes.TaskIdInvalid or
            ValidationErrorCodes.TaskIdDuplicate or
            ValidationErrorCodes.TaskTypeRequired or
            ValidationErrorCodes.TaskTypeInvalid or
            ValidationErrorCodes.TaskConfigurationInvalid or
            ValidationErrorCodes.DependencyNotFound or
            ValidationErrorCodes.DependencySelfReference or
            ValidationErrorCodes.DependencyDuplicate or
            ValidationErrorCodes.BindingParameterNotFound or
            ValidationErrorCodes.BindingTaskNotFound or
            ValidationErrorCodes.BindingSourceUnsupported or
            ValidationErrorCodes.ParameterDefaultTypeMismatch or
            ValidationErrorCodes.TriggerRuleUnsupported or
            ValidationErrorCodes.GraphCycleDetected or
            ValidationErrorCodes.ContractUnknownProperty or
            ValidationErrorCodes.SchemaVersionUnsupported or
            ValidationErrorCodes.WorkflowNameInvalid or
            ValidationErrorCodes.TaskNameInvalid or
            ValidationErrorCodes.DescriptionInvalid or
            ValidationErrorCodes.DependencyInvalid or
            ValidationErrorCodes.InputInvalid or
            ValidationErrorCodes.ParameterInvalid or
            ValidationErrorCodes.ParameterTypeUnsupported or
            ValidationErrorCodes.ParameterDefaultForbidden or
            ValidationErrorCodes.BindingInvalid or
            ValidationErrorCodes.ContractInvalid or
            ValidationErrorCodes.ContractDuplicateProperty or
            ValidationErrorCodes.MediaTypeUnsupported =>
                (FailureCategory.Validation, FailureRecoverability.RequiresIntervention),
            _ => _entries.GetValueOrDefault(code)
        };
}
