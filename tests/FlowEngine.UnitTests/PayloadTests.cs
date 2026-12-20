using FlowEngine.Application.Execution;
using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Workflows;
using FlowEngine.Engine.Execution;
using Newtonsoft.Json.Linq;

namespace FlowEngine.UnitTests;

public class PayloadTests
{
    [Theory]
    [InlineData("Integer", "9223372036854775807", true)]
    [InlineData("Integer", "-9223372036854775808", true)]
    [InlineData("Integer", "9223372036854775808", false)]
    [InlineData("Integer", "1.0", false)]
    [InlineData("Integer", "'1'", false)]
    [InlineData("String", "'1'", true)]
    [InlineData("Number", "1.5", true)]
    [InlineData("Number", "1", true)]
    [InlineData("Boolean", "true", true)]
    [InlineData("Boolean", "'true'", false)]
    [InlineData("Object", "{x:null}", true)]
    [InlineData("Array", "[null]", true)]
    public void Parameters(string type, string json, bool valid)
    {
        var task = WorkflowTask.Create("a", "A", "test.run", [], new JObject(), new Dictionary<string, InputBinding>()).Value;
        var definition = WorkflowDefinition.Create("w", "W", 1, [task], new Dictionary<string, WorkflowParameterDefinition>
        { ["x"] = WorkflowParameterDefinition.Create(Enum.Parse<WorkflowParameterType>(type), true).Value }).Value;
        var value = JToken.Parse(json);
        var result = RuntimeParameters.Resolve(new(definition, new(new Dictionary<string, JToken> { ["x"] = value })), new(), 2, default);
        Assert.Equal(valid, result.IsSuccess);
        if (valid) Assert.True(JToken.DeepEquals(value, result.Value.Read()["x"]));
        else Assert.Equal("parameter_type_mismatch", result.Errors.Single().Code);
        var errors = RuntimeParameters.Resolve(new(definition, new(new Dictionary<string, JToken> { ["X"] = value })), new(), 2, default);
        Assert.Equal(["parameter_unknown", "parameter_required"], errors.Errors.Select(e => e.Code));
        var nul = RuntimeParameters.Resolve(new(definition, new(new Dictionary<string, JToken> { ["x"] = JValue.CreateNull() })), new(), 1, default);
        Assert.Equal("parameter_null_not_allowed", nul.Errors.Single().Code);
    }

    [Fact]
    public void CompactBytesAndDepth()
    {
        var obj = new JObject { ["x"] = new JArray("é😀\n\"\\", JValue.CreateNull()) };
        var values = obj.Properties().ToDictionary(p => p.Name, p => p.Value);
        var length = System.Text.Encoding.UTF8.GetByteCount(obj.ToString(Newtonsoft.Json.Formatting.None));
        Assert.True(Payload.TryMeasure(values, length, 2, default, out var size));
        Assert.Equal(length, size);
        Assert.False(Payload.TryMeasure(values, length - 1, 2, default, out _));
        Assert.False(Payload.TryMeasure(values, length, 1, default, out _));
        values["x"] = new JValue(DateTime.UtcNow);
        Assert.False(Payload.TryMeasure(values, length, 2, default, out _));
    }

    [Fact]
    public void InvalidConfigurationAndBoundaries()
    {
        Assert.False(new ExecutionOptions { MaxTaskInputBytes = 0 }.IsValid);
        Assert.False(new ArtifactOptions { MaxArtifactBytes = -1 }.IsValid);
        Assert.False(new ArtifactOptions { CleanupInterval = TimeSpan.Zero }.IsValid);
        Assert.False(new ArtifactOptions { Root = "relative" }.IsValid);
        Assert.True(ArtifactMetadata.Create(" ").IsFailure);
        var id = Guid.CreateVersion7();
        var envelope = new JObject { ["kind"] = "flowengine.artifact", ["artifactId"] = id.ToString() };
        Assert.True(ArtifactReference.TryParse(envelope, out var parsed));
        Assert.Equal(id, parsed);
        envelope["extra"] = false;
        Assert.False(ArtifactReference.TryParse(envelope, out _));
        envelope.Remove("extra");
        envelope["artifactId"] = Guid.Empty.ToString();
        Assert.False(ArtifactReference.TryParse(envelope, out _));
    }

    [Fact]
    public void ResolvedDefaultsCountAgainstBudget()
    {
        var task = WorkflowTask.Create("a", "A", "test.run", [], new JObject(), new Dictionary<string, InputBinding>()).Value;
        var definition = WorkflowDefinition.Create("w", "W", 1, [task], new Dictionary<string, WorkflowParameterDefinition>
        { ["x"] = WorkflowParameterDefinition.Create(WorkflowParameterType.Integer, value: 0).Value }).Value;
        var invalid = RuntimeParameters.Resolve(new(definition, JsonValues.Empty), new() { MaxRuntimeParameterBytes = 6 }, 1, default);
        Assert.Equal("runtime_parameter_limit_exceeded", invalid.Errors.Single().Code);
        var valid = RuntimeParameters.Resolve(new(definition, JsonValues.Empty), new() { MaxRuntimeParameterBytes = 7 }, 1, default);
        Assert.True(valid.IsSuccess);
    }
}
