using FlowEngine.Domain.Validation;
using FlowEngine.Domain.Workflows;

namespace FlowEngine.Application.Workflows;

public interface IWorkflowPlanner
{
    Result<ExecutionPlan> Plan(WorkflowDefinition workflow, CancellationToken cancellationToken = default);
}
