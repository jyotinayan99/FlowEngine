namespace FlowEngine.Domain.Execution;

public enum FailureStage
{
    Unknown = 0,
    Submission,
    Admission,
    Scheduling,
    InputResolution,
    HandlerResolution,
    HandlerExecution,
    HandlerCleanup,
    OutputValidation,
    OutputPublication,
    ExecutionFinalization,
    RetentionCleanup
}
