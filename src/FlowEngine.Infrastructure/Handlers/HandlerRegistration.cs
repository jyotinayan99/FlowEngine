using FlowEngine.Application.Execution;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FlowEngine.Infrastructure;

public static class HandlerRegistration
{
    public static IServiceCollection AddFlowEngineTasks(this IServiceCollection services, Action<TaskRegistrations> configure)
    {
        configure(new TaskRegistrations(services));
        services.TryAddSingleton<IHandlerRegistry, HandlerRegistry>();
        return services;
    }
}
