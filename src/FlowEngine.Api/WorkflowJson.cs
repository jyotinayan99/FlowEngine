using FlowEngine.Contracts.Workflows;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace FlowEngine.Api;

public sealed class ApiLimits
{
    public int MaxRequestBodyBytes { get; init; } = 8388608;
    public int MaxJsonDepth { get; init; } = 64;
}

public static class WorkflowJson
{
    public static void Configure(JsonSerializerSettings settings, int depth)
    {
        settings.ContractResolver = new CamelCasePropertyNamesContractResolver
        {
            NamingStrategy = new CamelCaseNamingStrategy(processDictionaryKeys: false, overrideSpecifiedNames: true)
        };
        settings.MissingMemberHandling = MissingMemberHandling.Error;
        settings.MaxDepth = depth;
        settings.DateParseHandling = DateParseHandling.None;
        settings.MetadataPropertyHandling = MetadataPropertyHandling.Ignore;
        settings.TypeNameHandling = TypeNameHandling.None;
        settings.FloatParseHandling = FloatParseHandling.Double;
        settings.StringEscapeHandling = StringEscapeHandling.Default;
        settings.Converters.Add(new StringEnumConverter
        {
            NamingStrategy = new CamelCaseNamingStrategy()
        });
        settings.Converters.Add(new StrictContractJsonConverter<WorkflowDefinitionDto>());
        settings.Converters.Add(new StrictContractJsonConverter<WorkflowTaskDto>());
        settings.Converters.Add(new StrictContractJsonConverter<WorkflowParameterDto>());
        settings.Converters.Add(new StrictContractJsonConverter<InputBindingDto>());
    }

    public static JsonSerializerSettings CreateStrictSettings(int depth)
    {
        var settings = new JsonSerializerSettings();
        Configure(settings, depth);
        return settings;
    }

    private sealed class StrictContractJsonConverter<T> : JsonConverter
    {
        public override bool CanConvert(Type objectType) => objectType == typeof(T);

        public override object? ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.Null)
                return null;

            var token = JObject.Load(reader, new JsonLoadSettings
            {
                DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
            });
            ValidateContractToken(typeof(T), token);
            var settings = CreateStrictSettings(serializer.MaxDepth ?? 64);
            settings.Converters.Clear();
            return token.ToObject<T>(JsonSerializer.Create(settings));
        }

        public override bool CanWrite => false;

        public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer) =>
            throw new NotSupportedException();
    }

    private static void ValidateContractToken(Type type, JToken token)
    {
        if (type == typeof(WorkflowDefinitionDto))
        {
            var root = RequireObject(token);
            ValidateProperties(root,
                ("schemaVersion", JTokenType.Integer),
                ("id", JTokenType.String),
                ("name", JTokenType.String),
                ("description", JTokenType.String),
                ("version", JTokenType.Integer),
                ("parameters", JTokenType.Object),
                ("tasks", JTokenType.Array));
            if (root["parameters"] is JObject parameters)
                foreach (var parameter in parameters.Properties())
                    if (parameter.Value is not null)
                        ValidateContractToken(typeof(WorkflowParameterDto), parameter.Value);
            if (root["tasks"] is JArray tasks)
                foreach (var task in tasks)
                    ValidateContractToken(typeof(WorkflowTaskDto), task);
        }
        else if (type == typeof(WorkflowTaskDto))
        {
            var task = RequireObject(token);
            ValidateProperties(task,
                ("id", JTokenType.String),
                ("name", JTokenType.String),
                ("type", JTokenType.String),
                ("description", JTokenType.String),
                ("dependsOn", JTokenType.Array),
                ("triggerRule", JTokenType.String),
                ("configuration", JTokenType.Object),
                ("inputs", JTokenType.Object));
            if (task["dependsOn"] is JArray dependencies)
                foreach (var dependency in dependencies)
                    RequireType(dependency, JTokenType.String, "/dependsOn");
            if (task["inputs"] is JObject inputs)
                foreach (var binding in inputs.Properties())
                    ValidateContractToken(typeof(InputBindingDto), binding.Value);
        }
        else if (type == typeof(WorkflowParameterDto))
        {
            var parameter = RequireObject(token);
            ValidateProperties(parameter,
                ("type", JTokenType.String),
                ("required", JTokenType.Boolean),
                ("default", null));
        }
        else if (type == typeof(InputBindingDto))
        {
            var binding = RequireObject(token);
            ValidateProperties(binding,
                ("source", JTokenType.String),
                ("value", null),
                ("name", JTokenType.String),
                ("taskId", JTokenType.String),
                ("outputName", JTokenType.String));
        }
    }

    private static JObject RequireObject(JToken token) =>
        token as JObject ?? throw new JsonSerializationException("Expected a JSON object.");

    private static void RequireType(JToken? token, JTokenType type, string path)
    {
        if (token is null || token.Type != type)
            throw new JsonSerializationException($"Invalid JSON type at {path}.");
    }

    private static void ValidateProperties(JObject value, params (string Name, JTokenType? Type)[] properties)
    {
        var allowed = properties.Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var property in value.Properties())
            if (!allowed.Contains(property.Name))
                throw new JsonSerializationException($"Unknown property '{property.Name}'.");

        foreach (var (name, type) in properties)
        {
            if (type is not null && value[name] is { } propertyValue)
            {
                if (propertyValue.Type != JTokenType.Null)
                    RequireType(propertyValue, type.Value, "/" + name);
            }
        }
    }
}
