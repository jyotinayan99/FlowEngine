using FlowEngine.Contracts.Workflows;
using FlowEngine.Domain.Validation;
using Microsoft.AspNetCore.Mvc;
using static FlowEngine.Domain.Validation.ValidationErrorCodes;

namespace FlowEngine.Api;

public sealed class WorkflowProblem : ProblemDetails
{
    public required string TraceId { get; init; }
    public required ValidationErrorDto[] Errors { get; init; }
    public bool ErrorsTruncated { get; init; }
}

internal static class WorkflowProblems
{
    public static ObjectResult Contract(ActionContext context)
    {
        var key = context.ModelState.Keys.FirstOrDefault(k => k.StartsWith('$'));
        var pointer = string.Empty;
        if (key is not null && !key.Contains('\''))
        {
            var segments = key.TrimStart('$', '.').Replace("[", ".").Replace("]", "").Split('.', StringSplitOptions.RemoveEmptyEntries);
            pointer = ValidationUtilities.JsonPointer(segments);
        }
        return Response(Create(context.HttpContext, 400, pointer));
    }

    public static ObjectResult Validation(HttpContext context, IReadOnlyList<ValidationError> errors, int maximum) =>
        Response(new WorkflowProblem
        {
            Type = "urn:flowengine:problem:workflow-validation",
            Title = "Workflow validation failed",
            Status = 422,
            Detail = "The submitted workflow contains validation errors.",
            TraceId = context.TraceIdentifier,
            Errors = errors.Take(maximum).Select(e => new ValidationErrorDto(e.Code, e.Message, e.Path)).ToArray(),
            ErrorsTruncated = errors.Count > maximum
        });

    private static ObjectResult Response(WorkflowProblem problem) =>
        new(problem) { StatusCode = problem.Status, ContentTypes = { "application/problem+json" } };

    private static WorkflowProblem Create(HttpContext context, int status, string path)
    {
        var (code, message) = status switch
        {
            400 => (ContractInvalid, "Malformed JSON or invalid workflow contract."),
            413 => (RequestTooLarge, "Request body exceeds the configured limit."),
            415 => (MediaTypeUnsupported, "Expected a JSON request body."),
            _ => (InternalError, "An unexpected error occurred.")
        };
        return new()
        {
            Type = "urn:flowengine:problem:" + code.ToLowerInvariant().Replace('_', '-'),
            Title = message,
            Status = status,
            TraceId = context.TraceIdentifier,
            Errors = [new(code, message, path)]
        };
    }

    public static Task Write(HttpContext context, int status)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(Create(context, status, ""), options: null,
            contentType: "application/problem+json", cancellationToken: context.RequestAborted);
    }
}
