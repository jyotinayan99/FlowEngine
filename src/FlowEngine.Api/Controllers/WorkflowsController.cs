using System.Diagnostics;
using FlowEngine.Api.Mapping;
using FlowEngine.Application.Workflows;
using FlowEngine.Contracts.Workflows;
using Microsoft.AspNetCore.Mvc;

namespace FlowEngine.Api.Controllers;

[ApiController]
[Route("api/v1/workflows")]
[ProducesResponseType<WorkflowProblem>(400, "application/problem+json")]
[ProducesResponseType<WorkflowProblem>(413, "application/problem+json")]
[ProducesResponseType<WorkflowProblem>(415, "application/problem+json")]
[ProducesResponseType<WorkflowProblem>(422, "application/problem+json")]
[ProducesResponseType<WorkflowProblem>(500, "application/problem+json")]
public sealed class WorkflowsController(WorkflowDefinitionMapper mapper, IWorkflowPlanner planner,
    WorkflowLimits limits, ILogger<WorkflowsController> logger) : ControllerBase
{
    [HttpPost("validate")]
    [ProducesResponseType<WorkflowValidationResponse>(200)]
    public IActionResult Validate([FromBody] WorkflowDefinitionDto workflow, CancellationToken token) =>
        Analyze(workflow, ExecutionPlanMapper.Validation, token);

    [HttpPost("plan")]
    [ProducesResponseType<ExecutionPlanResponse>(200)]
    public IActionResult Plan([FromBody] WorkflowDefinitionDto workflow, CancellationToken token) =>
        Analyze(workflow, ExecutionPlanMapper.Plan, token);

    private IActionResult Analyze(WorkflowDefinitionDto dto, Func<ExecutionPlan, object> response, CancellationToken token)
    {
        long start = Stopwatch.GetTimestamp();
        var definition = mapper.Map(dto, token);
        var plan = definition.IsSuccess ? planner.Plan(definition.Value, token) : null;
        var errors = plan?.Errors ?? definition.Errors;
        logger.LogInformation(
            "Workflow {WorkflowId} v{WorkflowVersion} trace {TraceId}: {TaskCount} tasks, {EdgeCount} edges, valid {Valid}, {ErrorCount} errors in {DurationMs} ms",
            definition.IsSuccess ? definition.Value.Id : null, dto.Version, HttpContext.TraceIdentifier,
            dto.Tasks?.Length, plan is { IsSuccess: true } ? plan.Value.Edges.Length : null,
            errors.IsEmpty, errors.Length, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        return plan is { IsSuccess: true } ? Ok(response(plan.Value))
            : WorkflowProblems.Validation(HttpContext, errors, limits.MaxValidationErrors);
    }
}
