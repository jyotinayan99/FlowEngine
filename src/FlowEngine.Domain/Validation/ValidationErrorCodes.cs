namespace FlowEngine.Domain.Validation;

/// <summary>Stable machine-readable validation error codes.</summary>
public static class ValidationErrorCodes
{
    public const string WorkflowIdRequired = "WORKFLOW_ID_REQUIRED";
    public const string WorkflowIdInvalid = "WORKFLOW_ID_INVALID";
    public const string WorkflowVersionInvalid = "WORKFLOW_VERSION_INVALID";
    public const string WorkflowTasksRequired = "WORKFLOW_TASKS_REQUIRED";
    public const string WorkflowLimitExceeded = "WORKFLOW_LIMIT_EXCEEDED";

    public const string TaskIdRequired = "TASK_ID_REQUIRED";
    public const string TaskIdInvalid = "TASK_ID_INVALID";
    public const string TaskIdDuplicate = "TASK_ID_DUPLICATE";
    public const string TaskTypeRequired = "TASK_TYPE_REQUIRED";
    public const string TaskTypeInvalid = "TASK_TYPE_INVALID";
    public const string TaskConfigurationInvalid = "TASK_CONFIGURATION_INVALID";

    public const string DependencyNotFound = "DEPENDENCY_NOT_FOUND";
    public const string DependencySelfReference = "DEPENDENCY_SELF_REFERENCE";
    public const string DependencyDuplicate = "DEPENDENCY_DUPLICATE";

    public const string BindingParameterNotFound = "BINDING_PARAMETER_NOT_FOUND";
    public const string BindingTaskNotFound = "BINDING_TASK_NOT_FOUND";
    public const string BindingSourceUnsupported = "BINDING_SOURCE_UNSUPPORTED";
    public const string ParameterDefaultTypeMismatch = "PARAMETER_DEFAULT_TYPE_MISMATCH";
    public const string TriggerRuleUnsupported = "TRIGGER_RULE_UNSUPPORTED";
    public const string GraphCycleDetected = "GRAPH_CYCLE_DETECTED";
    public const string ContractUnknownProperty = "CONTRACT_UNKNOWN_PROPERTY";
    public const string SchemaVersionUnsupported = "SCHEMA_VERSION_UNSUPPORTED";
    public const string WorkflowNameInvalid = "WORKFLOW_NAME_INVALID";
    public const string TaskNameInvalid = "TASK_NAME_INVALID";
    public const string DescriptionInvalid = "DESCRIPTION_INVALID";
    public const string DependencyInvalid = "DEPENDENCY_INVALID";
    public const string InputInvalid = "INPUT_INVALID";
    public const string ParameterInvalid = "PARAMETER_INVALID";
    public const string ParameterTypeUnsupported = "PARAMETER_TYPE_UNSUPPORTED";
    public const string ParameterDefaultForbidden = "PARAMETER_DEFAULT_FORBIDDEN";
    public const string BindingInvalid = "BINDING_INVALID";
    public const string ContractInvalid = "CONTRACT_INVALID";
    public const string ContractDuplicateProperty = "CONTRACT_DUPLICATE_PROPERTY";
    public const string RequestTooLarge = "REQUEST_TOO_LARGE";
    public const string MediaTypeUnsupported = "MEDIA_TYPE_UNSUPPORTED";
    public const string InternalError = "INTERNAL_ERROR";
}
