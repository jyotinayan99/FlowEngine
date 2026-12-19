namespace FlowEngine.Domain.Validation;

/// <summary>Describes one domain or contract validation failure.</summary>
public sealed record ValidationError
{
    public ValidationError(string code, string message, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ArgumentNullException.ThrowIfNull(path);

        Code = code;
        Message = message;
        Path = path;
    }

    public string Code { get; }

    public string Message { get; }

    public string Path { get; }
}
