using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace FlowEngine.Contracts.Workflows;

public sealed class WorkflowDefinitionDto
{
    public int SchemaVersion { get; init; }
    public string? Id { get; init; }
    public string? Name { get; init; }
    public string? Description { get; init; }
    public int Version { get; init; }
    public Dictionary<string, WorkflowParameterDto?>? Parameters { get; init; } = [];
    public WorkflowTaskDto?[]? Tasks { get; init; }
}

public sealed class WorkflowTaskDto
{
    public string? Id { get; init; }
    public string? Name { get; init; }
    public string? Type { get; init; }
    public string? Description { get; init; }
    public string[]? DependsOn { get; init; } = [];
    public string? TriggerRule { get; init; } = "allSucceeded";
    private JToken? _configuration;
    [JsonProperty("configuration")]
    public JToken? Configuration
    {
        get => _configuration;
        init
        {
            _configuration = value;
            HasConfiguration = true;
        }
    }
    [JsonIgnore]
    public bool HasConfiguration { get; private set; }
    public Dictionary<string, InputBindingDto?>? Inputs { get; init; } = [];
}

public sealed class WorkflowParameterDto
{
    public string? Type { get; init; }
    public bool Required { get; init; }
    private JToken? _default;
    [JsonProperty("default")]
    public JToken? Default
    {
        get => _default;
        init
        {
            _default = value;
            HasDefault = true;
        }
    }
    [JsonIgnore]
    public bool HasDefault { get; private set; }
}

public sealed class InputBindingDto
{
    public string? Source { get; init; }
    private JToken? _value;
    [JsonProperty("value")]
    public JToken? Value
    {
        get => _value;
        init
        {
            _value = value;
            HasValue = true;
        }
    }
    [JsonIgnore]
    public bool HasValue { get; private set; }
    private bool _hasName;
    public string? Name { get; init { field = value; _hasName = true; } }
    public bool HasName() => _hasName;
    private bool _hasTaskId;
    public string? TaskId { get; init { field = value; _hasTaskId = true; } }
    public bool HasTaskId() => _hasTaskId;
    private bool _hasOutputName;
    public string? OutputName { get; init { field = value; _hasOutputName = true; } }
    public bool HasOutputName() => _hasOutputName;
}

public sealed record WorkflowValidationResponse(bool Valid, string WorkflowId, int WorkflowVersion,
    int SchemaVersion, int TaskCount, int EdgeCount);

public sealed record ExecutionPlanResponse(string WorkflowId, int WorkflowVersion, int SchemaVersion,
    int TaskCount, int EdgeCount, IEnumerable<string> RootTasks, IEnumerable<string> TerminalTasks,
    IEnumerable<string> TopologicalOrder, IEnumerable<IEnumerable<string>> Stages, IEnumerable<DependencyEdgeResponse> Edges);

public sealed record DependencyEdgeResponse(string Source, string Target, string[] Origins);
public sealed record ValidationErrorDto(string Code, string Message, string Path);
