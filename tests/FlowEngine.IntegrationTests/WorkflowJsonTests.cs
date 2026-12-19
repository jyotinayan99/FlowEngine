using FlowEngine.Api;
using FlowEngine.Contracts.Workflows;
using Newtonsoft.Json;

namespace FlowEngine.IntegrationTests;

public class WorkflowJsonTests
{
    [Theory]
    [InlineData("{\"version\":1,\"version\":2}")]
    [InlineData("{\"tasks\":[{\"configuration\":{\"x\":1,\"x\":2}}]}")]
    [InlineData("{\"tasks\":[{\"inputs\":{\"x\":{\"value\":[{\"y\":0,\"y\":1}]}}}]}")]
    [InlineData("{\"parameters\":{\"x\":{},\"x\":{}}}")]
    [InlineData("{\"Version\":1}")]
    [InlineData("{\"version\":\"1\"}")]
    public void RejectsInvalidDocuments(string json)
    {
        var settings = WorkflowJson.CreateStrictSettings(64);
        Assert.ThrowsAny<JsonException>(() => JsonConvert.DeserializeObject<WorkflowDefinitionDto>(json, settings));
    }

    [Fact]
    public void PreservesDateStringsAndMetadataKeys()
    {
        var settings = WorkflowJson.CreateStrictSettings(64);
        const string json = """{"tasks":[{"configuration":{"$type":"custom","date":"2026-01-01T00:00:00Z"}}]}""";
        var dto = JsonConvert.DeserializeObject<WorkflowDefinitionDto>(json, settings)!;
        var config = dto.Tasks![0]!.Configuration!;
        Assert.Equal("custom", (string?)config["$type"]);
        Assert.Equal(Newtonsoft.Json.Linq.JTokenType.String, config["date"]!.Type);
        Assert.Contains("custom", JsonConvert.SerializeObject(dto, settings));
    }
}
