using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Workflows;
using Newtonsoft.Json.Linq;

namespace FlowEngine.Application.Execution;

public sealed record TaskExecutionContext(Guid WorkflowExecutionId, Guid TaskExecutionId, Guid AttemptId,
    string WorkflowId, int WorkflowVersion, string TaskId, string TaskType, int AttemptNumber, JToken Configuration, JsonValues Inputs, ITaskArtifacts Artifacts);
