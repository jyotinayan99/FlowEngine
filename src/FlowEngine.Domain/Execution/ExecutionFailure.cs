using System.Collections.Immutable;
using FlowEngine.Domain.Validation;

namespace FlowEngine.Domain.Execution;

public sealed record ExecutionFailure
{
    public ExecutionFailure(string code, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        Code = code;
        Message = message;
    }

    public ImmutableArray<ValidationError> Errors { get; init; } = [];
    public string Code { get; }
    public string Message { get; }
}
