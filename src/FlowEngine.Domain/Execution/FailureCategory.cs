namespace FlowEngine.Domain.Execution;

public enum FailureCategory
{
    Unknown = 0,
    Validation,
    Admission,
    InputResolution,
    HandlerResolution,
    Configuration,
    HandlerExecution,
    OutputValidation,
    ResourceLimit,
    Infrastructure,
    Dependency,
    Cleanup,
    EngineInvariant
}
