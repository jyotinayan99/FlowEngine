using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Workflows;

namespace FlowEngine.Application.Execution;

public sealed record WorkflowExecutionRequest(WorkflowDefinition Definition, JsonValues Parameters);
