using FlowEngine.Application.Execution;
using FlowEngine.Engine.Execution;
using FlowEngine.Infrastructure;
using Microsoft.Extensions.Options;

namespace FlowEngine.Api;

internal sealed class ExecutionHosting(ExecutionManager manager) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        manager.Start();
        return Task.CompletedTask;
    }
    public Task StopAsync(CancellationToken cancellationToken) => manager.StopAsync().WaitAsync(cancellationToken);

    internal static void Register(IServiceCollection services)
    {
        services.AddOptions<ExecutionOptions>().BindConfiguration("Execution")
            .Validate(o => o.IsValid, "Execution limits must be positive.").ValidateOnStart();
        services.AddOptions<ArtifactOptions>().BindConfiguration("Execution:Artifacts")
            .Validate(o => o.IsValid, "Expected an absolute artifact root and positive limits.").ValidateOnStart();
        services.AddSingleton(p => p.GetRequiredService<IOptions<ArtifactOptions>>().Value);
        services.AddArtifactStorage();
        services.AddFlowEngineTasks(_ => { });
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IRuntimeInputs, RuntimeInputs>();
        services.AddSingleton(p =>
        {
            var logger = p.GetRequiredService<ILogger<ExecutionManager>>();
            return new ExecutionManager(p.GetRequiredService<Application.Workflows.IWorkflowPlanner>(),
                p.GetRequiredService<IOptions<ExecutionOptions>>().Value, p.GetRequiredService<TimeProvider>(),
                p.GetRequiredService<IRuntimeInputs>(), p.GetRequiredService<IHandlerRegistry>(),
                (id, type) => logger.LogError("Execution {ExecutionId} encountered {ExceptionType}", id, type),
                p.GetRequiredService<Application.Workflows.WorkflowLimits>(), p.GetRequiredService<IArtifactStore>(),
                p.GetRequiredService<ArtifactOptions>());
        });
        services.AddSingleton<IExecutionManager>(p => p.GetRequiredService<ExecutionManager>());
        services.AddHostedService<ExecutionHosting>();
    }
}
