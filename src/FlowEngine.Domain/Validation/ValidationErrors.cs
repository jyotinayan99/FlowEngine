namespace FlowEngine.Domain.Validation;

// Retain one extra error so the HTTP boundary can distinguish an exact fit from overflow.
public sealed class ValidationErrors(int limit)
{
    private readonly List<ValidationError> _items = [];
    public bool Any => _items.Count != 0;
    public bool Overflow => _items.Count > limit;

    public void Add(string code, string message, string path)
    {
        if (!Overflow)
            _items.Add(new(code, message, path));
    }

    public void Include(IEnumerable<ValidationError> errors, string prefix)
    {
        foreach (var error in errors)
        {
            if (Overflow) break;
            Add(error.Code, error.Message, prefix + error.Path);
        }
    }

    public Result<T> Failure<T>() => Result<T>.Failure(_items);
}
