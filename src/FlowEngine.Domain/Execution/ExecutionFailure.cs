using System.Collections.Immutable;
using FlowEngine.Domain.Validation;

namespace FlowEngine.Domain.Execution;

public sealed record RelatedFailure(string Code, string Message, FailureCategory Category,
    FailureStage Stage, FailureRecoverability Recoverability);

public sealed record DependencyFailure(string TaskId, TaskExecutionStatus Status);

public sealed record ExecutionFailure
{
    public ExecutionFailure(string code, string message, FailureStage stage = FailureStage.Unknown)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        if (!Enum.IsDefined(stage)) throw new ArgumentOutOfRangeException(nameof(stage));
        Code = code;
        Message = message;
        Stage = stage;
        (Category, Recoverability) = FailureCatalogue.Lookup(code);
    }

    public static ExecutionFailure Handler(string code, string message, FailureCategory category, FailureRecoverability recoverability)
    {
        if (category is not (FailureCategory.Configuration or FailureCategory.HandlerExecution or FailureCategory.OutputValidation
            or FailureCategory.ResourceLimit or FailureCategory.Infrastructure or FailureCategory.Unknown) || !Enum.IsDefined(recoverability))
            throw new ArgumentException("Unsupported handler classification.");
        return new(code, message, FailureStage.HandlerExecution) { Category = category, Recoverability = recoverability };
    }

    public string Code { get; }
    public string Message { get; internal init; }
    public FailureCategory Category { get; private init; }
    public FailureStage Stage { get; internal init; }
    public FailureRecoverability Recoverability { get; private init; }
    public string? SourceTaskId { get; internal init; }
    public ImmutableArray<ValidationError> Errors { get; init; } = [];
    public bool ErrorsTruncated { get; internal init; }
    public ImmutableArray<RelatedFailure> RelatedFailures { get; private init; } = [];
    public bool RelatedFailuresTruncated { get; private init; }
    public ImmutableArray<DependencyFailure> Dependencies { get; internal init; } = [];
    public int UnsuccessfulPredecessorCount { get; internal init; }
    public bool DependenciesTruncated => UnsuccessfulPredecessorCount > Dependencies.Length;

    internal ExecutionFailure WithRelated(ExecutionFailure other, int limit) =>
        RelatedFailures.Length >= limit ? this with { RelatedFailuresTruncated = true }
        : this with { RelatedFailures = RelatedFailures.Add(new(other.Code, other.Message, other.Category, other.Stage, other.Recoverability)) };
}
