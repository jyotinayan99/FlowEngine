using FlowEngine.Domain.Workflows;

namespace FlowEngine.Domain.Execution;

public enum WorkflowExecutionStatus { Pending, Running, Cancelling, Succeeded, Failed, Cancelled }
