namespace FlowEngine.Application.Execution;

public sealed record HandlerLease(ITaskHandler Handler, IAsyncDisposable Scope) : IAsyncDisposable
{
    public ValueTask DisposeAsync() => Scope.DisposeAsync();
}
