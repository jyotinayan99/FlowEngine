using System.Collections.Immutable;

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
