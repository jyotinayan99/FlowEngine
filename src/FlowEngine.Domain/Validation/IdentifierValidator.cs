using System.Text.RegularExpressions;

namespace FlowEngine.Domain.Validation;

/// <summary>Validates restricted workflow identifiers and task type identifiers.</summary>
public static partial class IdentifierValidator
{
    private const string _identifierPattern = @"^[a-z][a-z0-9_-]{0,127}\z";
    private const string _taskTypePattern = @"^[a-z][a-z0-9_-]*(\.[a-z][a-z0-9_-]*)+\z";

    [GeneratedRegex(_identifierPattern, RegexOptions.CultureInvariant)]
    private static partial Regex IdentifierRegex();

    [GeneratedRegex(_taskTypePattern, RegexOptions.CultureInvariant)]
    private static partial Regex TaskTypeRegex();

    public static bool IsValidIdentifier(string? value) =>
        value is not null
        && value.Length <= 128
        && IdentifierRegex().IsMatch(value);

    public static bool IsValid(string? value) => IsValidIdentifier(value);

    public static bool IsValidTaskType(string? value) =>
        value is not null
        && value.Length <= 128
        && TaskTypeRegex().IsMatch(value);
}
