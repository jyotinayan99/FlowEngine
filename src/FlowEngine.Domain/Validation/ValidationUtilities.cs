namespace FlowEngine.Domain.Validation;

/// <summary>Shared validation helpers for domain text and JSON Pointer values.</summary>
public static class ValidationUtilities
{
    public const int MaximumNameLength = 256;
    public const int MaximumDescriptionLength = 4096;

    public static bool IsValidName(string? value) =>
        value is not null
        && value.Length <= MaximumNameLength
        && !string.IsNullOrWhiteSpace(value);

    public static bool IsValidDescription(string? value) =>
        value is null || value.Length <= MaximumDescriptionLength;

    public static string EscapeJsonPointerSegment(string? segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        return segment.Replace("~", "~0", StringComparison.Ordinal)
            .Replace("/", "~1", StringComparison.Ordinal);
    }

    public static string JsonPointer(params string[] segments)
    {
        ArgumentNullException.ThrowIfNull(segments);
        if (segments.Length == 0)
            return string.Empty;

        return "/" + string.Join(
            "/",
            segments.Select(EscapeJsonPointerSegment));
    }
}
