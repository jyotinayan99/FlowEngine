namespace FlowEngine.Application.Execution;

// Distinguish two boundary failures from a constructor that itself throws an aggregate.
public sealed class HandlerResolutionCleanupException(Exception resolution, Exception cleanup)
    : AggregateException("Handler construction and scope disposal failed.", resolution, cleanup);
