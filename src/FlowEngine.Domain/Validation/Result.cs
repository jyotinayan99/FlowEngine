using System.Collections.Immutable;
using FlowEngine.Domain.Execution;

namespace FlowEngine.Domain.Validation;

/// <summary>Represents a successful value or one or more expected validation failures.</summary>
public sealed class Result<T>
{
    private readonly T? _value;

    private Result(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        _value = value;
        Errors = ImmutableArray<ValidationError>.Empty;
        IsSuccess = true;
    }

    private Result(ImmutableArray<ValidationError> errors)
    {
        if (errors.IsDefaultOrEmpty)
            throw new ArgumentException("A failure result requires at least one validation error.", nameof(errors));

        if (errors.Any(error => error is null))
            throw new ArgumentException("Errors cannot contain null.", nameof(errors));

        _value = default;
        Errors = errors;
        IsSuccess = false;
    }

    public ExecutionFailure? Diagnostic { get; private init; }
    public bool ErrorsTruncated { get; private init; }

    public static Result<T> Failure(IEnumerable<ValidationError> errors, int limit, FailureStage stage, bool truncated = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        using var iterator = errors.GetEnumerator();
        var builder = ImmutableArray.CreateBuilder<ValidationError>();
        while (builder.Count < limit && iterator.MoveNext()) builder.Add(iterator.Current);
        truncated |= builder.Count == limit && iterator.MoveNext();
        if (builder.Count == 0) throw new ArgumentException("Expected a failure.", nameof(errors));
        var bounded = builder.ToImmutable();
        var first = bounded[0];
        return new(bounded)
        {
            ErrorsTruncated = truncated,
            Diagnostic = new(first.Code, first.Message, stage) { Errors = bounded, ErrorsTruncated = truncated }
        };
    }

    public bool IsSuccess { get; }

    public bool IsFailure => !IsSuccess;

    public T Value
    {
        get
        {
            if (IsFailure)
                throw new InvalidOperationException("A failed result has no value.");

            return _value!;
        }
    }

    public ImmutableArray<ValidationError> Errors { get; }

    public static Result<T> Success(T value) => new(value);

    public static Result<T> Failure(ValidationError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new(ImmutableArray.Create(error));
    }

    public static Result<T> Failure(params ValidationError[] errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        return new(errors.ToImmutableArray());
    }

    public static Result<T> Failure(IEnumerable<ValidationError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        return new(errors.ToImmutableArray());
    }

    public static Result<T> Failure(ImmutableArray<ValidationError> errors) => new(errors);
}
