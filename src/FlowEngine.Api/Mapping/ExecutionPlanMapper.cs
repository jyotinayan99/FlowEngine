using FlowEngine.Application.Workflows;
using FlowEngine.Contracts.Workflows;

namespace FlowEngine.Api.Mapping;

internal static class ExecutionPlanMapper
{
    public static WorkflowValidationResponse Validation(ExecutionPlan plan) =>
        new(true, plan.WorkflowId, plan.WorkflowVersion, 1, plan.TopologicalOrder.Length, plan.Edges.Length);

    public static ExecutionPlanResponse Plan(ExecutionPlan plan) =>
        new(plan.WorkflowId, plan.WorkflowVersion, 1, plan.TopologicalOrder.Length, plan.Edges.Length,
            plan.RootTasks, plan.TerminalTasks, plan.TopologicalOrder,
            plan.Stages.Select(stage => stage.AsEnumerable()),
            plan.Edges.Select(edge => new DependencyEdgeResponse(edge.Source, edge.Target, edge.Origins switch
            {
                DependencyOrigin.Explicit => ["explicit"],
                DependencyOrigin.DataBinding => ["dataBinding"],
                DependencyOrigin.Both => ["explicit", "dataBinding"],
                _ => throw new InvalidOperationException("Unknown dependency origin.")
            })));
}
