using FlowEngine.Api;
using FlowEngine.Api.Mapping;
using FlowEngine.Application.Workflows;
using FlowEngine.Contracts.System;
using FlowEngine.Engine.Planning;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpLogging;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();
ExecutionHosting.Register(builder.Services);
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();
builder.Services.AddValidation();
builder.Services.AddHttpLogging(options =>
{
    options.LoggingFields = HttpLoggingFields.RequestProperties
        | HttpLoggingFields.ResponseStatusCode
        | HttpLoggingFields.Duration;
});

builder.Services.AddOptions<WorkflowLimits>().BindConfiguration("FlowEngine:Validation")
    .Validate(limits => limits.IsValid, "Workflow limits must be positive.").ValidateOnStart();
builder.Services.AddOptions<ApiLimits>().BindConfiguration("FlowEngine:Api")
    .Validate(limits => limits.MaxJsonDepth > 0 && limits.MaxRequestBodyBytes > 0, "API limits must be positive.")
    .ValidateOnStart();
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<WorkflowLimits>>().Value);
builder.Services.AddSingleton<IWorkflowPlanner, DagWorkflowPlanner>();
builder.Services.AddSingleton<WorkflowDefinitionMapper>();
builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context => WorkflowProblems.Contract(context);
    })
    .AddNewtonsoftJson(options =>
    {
        int depth = builder.Configuration.GetValue("FlowEngine:Api:MaxJsonDepth", 64);
        WorkflowJson.Configure(options.SerializerSettings, depth);
    });

var app = builder.Build();

app.UseHttpLogging();
app.UseExceptionHandler(handler => handler.Run(context => WorkflowProblems.Write(context, 500)));
app.UseStatusCodePages();
app.UseWhen(context => context.Request.Path.StartsWithSegments("/api/v1/workflows"),
    branch => branch.UseMiddleware<WorkflowRequestMiddleware>());
app.MapControllers();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = (context, report) =>
        context.Response.WriteAsJsonAsync(
            new { status = report.Status.ToString() },
            cancellationToken: context.RequestAborted)
});

app.MapGet("/api/v1/system/info", (IWebHostEnvironment environment) =>
    TypedResults.Ok(new SystemInfoResponse("FlowEngine", environment.EnvironmentName)));

app.Run();

// Allows the integration test host to bootstrap the API.
public partial class Program { }
