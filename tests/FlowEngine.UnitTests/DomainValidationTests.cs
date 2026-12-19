using System.Collections.Immutable;
using FlowEngine.Domain.Validation;

namespace FlowEngine.UnitTests;

public sealed class DomainValidationTests
{
    [Fact]
    public void Success_ContainsValueAndNoErrors()
    {
        var result = Result<int>.Success(42);

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Equal(42, result.Value);
        Assert.True(result.Errors.IsEmpty);
    }

    [Fact]
    public void Failure_ContainsErrorsAndValueAccessThrows()
    {
        var error = new ValidationError(
            ValidationErrorCodes.TaskIdRequired,
            "Task identifier must not be empty.",
            "/tasks/0/id");

        var result = Result<int>.Failure(error);

        Assert.False(result.IsSuccess);
        Assert.True(result.IsFailure);
        Assert.Equal(error, Assert.Single(result.Errors));
        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void Failure_RejectsEmptyErrorCollection()
    {
        Assert.Throws<ArgumentException>(() =>
            Result<int>.Failure(ImmutableArray<ValidationError>.Empty));
    }

    [Theory]
    [InlineData("extract")]
    [InlineData("a")]
    [InlineData("a1")]
    [InlineData("sales-extract_v2")]
    public void IdentifierValidator_AcceptsValidIdentifiers(string value)
    {
        Assert.True(IdentifierValidator.IsValidIdentifier(value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Extract")]
    [InlineData("1extract")]
    [InlineData("extract data")]
    [InlineData("extract\n")]
    [InlineData("extract.")]
    public void IdentifierValidator_RejectsInvalidIdentifiers(string? value)
    {
        Assert.False(IdentifierValidator.IsValidIdentifier(value));
    }

    [Fact]
    public void IdentifierValidator_EnforcesMaximumLength()
    {
        var valid = "a" + new string('b', 127);
        var invalid = "a" + new string('b', 128);

        Assert.True(IdentifierValidator.IsValidIdentifier(valid));
        Assert.False(IdentifierValidator.IsValidIdentifier(invalid));
    }

    [Theory]
    [InlineData("database.extract")]
    [InlineData("http.request")]
    [InlineData("custom_data.v2-transform")]
    public void IdentifierValidator_AcceptsValidTaskTypes(string value)
    {
        Assert.True(IdentifierValidator.IsValidTaskType(value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("database")]
    [InlineData("Database.extract")]
    [InlineData("database..extract")]
    [InlineData("database extract")]
    [InlineData("database.extract\n")]
    public void IdentifierValidator_RejectsInvalidTaskTypes(string? value)
    {
        Assert.False(IdentifierValidator.IsValidTaskType(value));
    }

    [Fact]
    public void ValidationUtilities_EscapesJsonPointerSegments()
    {
        Assert.Equal(
            "/tasks/0/inputs/a~1b~0c",
            ValidationUtilities.JsonPointer("tasks", "0", "inputs", "a/b~c"));
    }

    [Fact]
    public void ValidationUtilities_ValidatesNameAndDescriptionLimits()
    {
        Assert.True(ValidationUtilities.IsValidName("Sales Extract"));
        Assert.False(ValidationUtilities.IsValidName(" "));
        Assert.False(ValidationUtilities.IsValidName(new string('x', 257)));
        Assert.True(ValidationUtilities.IsValidDescription(null));
        Assert.True(ValidationUtilities.IsValidDescription(new string('x', 4096)));
        Assert.False(ValidationUtilities.IsValidDescription(new string('x', 4097)));
    }

    [Fact]
    public void Failure_CopiesErrorsAndRejectsNullEntries()
    {
        ValidationError[] source = [new("CODE", "Message", "")];
        var failure = Result<int>.Failure(source);
        source[0] = null!;
        Assert.Equal("CODE", Assert.Single(failure.Errors).Code);
        Assert.Throws<ArgumentException>(() => Result<int>.Failure(source));
    }
}
