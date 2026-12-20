using FlowEngine.Application.Execution;
using Microsoft.Extensions.DependencyInjection;

namespace FlowEngine.Infrastructure;

internal sealed class HandlerRegistry(IServiceScopeFactory factory) : IHandlerRegistry
{
    public async ValueTask<HandlerLease?> ResolveAsync(string type)
    {
        var scope = factory.CreateAsyncScope();
        try
        {
            var handler = scope.ServiceProvider.GetKeyedService<ITaskHandler>(type);
            if (handler != null) return new(handler, scope);
        }
        catch (Exception resolution)
        {
            try { await scope.DisposeAsync(); }
            catch (Exception cleanup) { throw new HandlerResolutionCleanupException(resolution, cleanup); }
            throw;
        }
        await scope.DisposeAsync();
        return null;
    }
}
