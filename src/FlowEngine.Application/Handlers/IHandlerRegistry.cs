namespace FlowEngine.Application.Execution;

public interface IHandlerRegistry
{
    ValueTask<HandlerLease?> ResolveAsync(string type);
    ValueTask<HandlerLease?> ResolveAsync(string type, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return ResolveAsync(type);
    }
}
