using System.Collections.Immutable;
using Newtonsoft.Json.Linq;

namespace FlowEngine.Domain.Execution;

public sealed class JsonValues(IReadOnlyDictionary<string, JToken> values)
{
    private readonly ImmutableDictionary<string, JToken> _values = Copy(values);
    public ImmutableDictionary<string, JToken> Read() => Copy(_values);
    private static ImmutableDictionary<string, JToken> Copy(IReadOnlyDictionary<string, JToken> source) =>
        source.ToImmutableDictionary(p => p.Key, p => p.Value.DeepClone(), StringComparer.Ordinal);
}
