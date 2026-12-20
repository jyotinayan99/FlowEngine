using System.Text;
using FlowEngine.Domain.Workflows;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace FlowEngine.Engine.Execution;

internal static class Payload
{
    internal static bool TryMeasure(IReadOnlyDictionary<string, JToken> values, long limit, int depth,
        CancellationToken token, out long size)
    {
        size = 0;
        using var sink = new Counter(limit, token);
        try
        {
            using var writer = new JsonTextWriter(sink) { AutoCompleteOnClose = false };
            writer.WriteStartObject();
            foreach (var (name, value) in values)
            {
                writer.WritePropertyName(name);
                if (!Write(value, writer, depth - 1, token)) return false;
            }
            writer.WriteEndObject();
            size = sink.Bytes;
            return true;
        }
        catch (LimitException) { return false; }
    }

    private static bool Write(JToken value, JsonWriter writer, int depth, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        switch (value)
        {
            case JObject obj when depth > 0:
                writer.WriteStartObject();
                foreach (var property in obj.Properties())
                {
                    writer.WritePropertyName(property.Name);
                    if (!Write(property.Value, writer, depth - 1, token)) return false;
                }
                writer.WriteEndObject();
                return true;
            case JArray array when depth > 0:
                writer.WriteStartArray();
                foreach (var child in array)
                    if (!Write(child, writer, depth - 1, token)) return false;
                writer.WriteEndArray();
                return true;
            case JValue scalar when scalar.Type is JTokenType.Boolean or JTokenType.String or JTokenType.Null ||
                WorkflowParameterDefinition.Matches(WorkflowParameterType.Number, scalar):
                scalar.WriteTo(writer);
                return true;
            default: return false;
        }
    }

    private sealed class LimitException : Exception;

    private sealed class Counter(long limit, CancellationToken token) : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;
        public long Bytes { get; private set; }
        public override void Write(char value) => Write(stackalloc char[] { value });
        public override void Write(string? value) => Write(value.AsSpan());
        public override void Write(char[] buffer, int index, int count) => Write(buffer.AsSpan(index, count));
        public override void Write(ReadOnlySpan<char> buffer)
        {
            token.ThrowIfCancellationRequested();
            var bytes = Encoding.GetByteCount(buffer);
            if (bytes > limit - Bytes) throw new LimitException();
            Bytes += bytes;
        }
    }
}
