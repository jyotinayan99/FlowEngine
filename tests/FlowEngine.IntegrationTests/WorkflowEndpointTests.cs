using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace FlowEngine.IntegrationTests;

public class WorkflowEndpointTests(IsolatedFactory factory) : IClassFixture<IsolatedFactory>
{
    private const string _route = "/api/v1/workflows/";
    private const string _minimal = """{"schemaVersion":1,"version":2,"id":"w","name":"W","tasks":[{"id":"a","name":"A","type":"custom.task"}]}""";
    private const string _parallel = """
        {"schemaVersion":1,"id":"w","version":1,"name":"W","parameters":{"p":{"type":"integer","default":1}},
        "tasks":[{"id":"z","name":"Z","type":"data.merge","triggerRule":"allCompleted","dependsOn":["a"],
        "inputs":{"one":{"source":"taskOutput","taskId":"a","outputName":"data"},
        "two":{"source":"taskOutput","taskId":"b","outputName":"data"},
        "three":{"source":"literal","value":null},"four":{"source":"parameter","name":"p"}}},
        {"id":"b","name":"B","type":"core.noop"},{"id":"a","name":"A","type":"core.noop"}]}
        """;

    private static async Task<JToken> Send(HttpClient client, string json, int status = 200,
        string action = "plan", string media = "application/json")
    {
        using var response = await client.PostAsync(_route + action, new StringContent(json, Encoding.UTF8, media));
        string text = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode == status, $"{response.StatusCode}: {text}");
        var result = JToken.Parse(text);
        if (status != 200)
        {
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            Assert.Equal(status, (int)result["status"]!);
            Assert.False(string.IsNullOrEmpty((string?)result["traceId"]));
            Assert.NotNull(((JArray)result["errors"]!)[0]!["path"]);
            Assert.NotNull(result["errorsTruncated"]);
        }
        return result;
    }

    [Fact]
    public async Task MinimalAndParallel()
    {
        using var client = factory.CreateClient();
        var valid = await Send(client, _minimal, action: "validate");
        Assert.True((bool)valid["valid"]!);
        Assert.Equal(2, (int)valid["workflowVersion"]!);
        Assert.Equal(0, (int)valid["edgeCount"]!);
        var plan = await Send(client, _parallel);
        Assert.Equal(2, (int)plan["edgeCount"]!);
        Assert.Equal("""["a","b"]""", plan["rootTasks"]!.ToString(Formatting.None));
        Assert.Equal("""["explicit","dataBinding"]""", ((JArray)plan["edges"]!)[0]!["origins"]!.ToString(Formatting.None));
        Assert.Equal("""["dataBinding"]""", ((JArray)plan["edges"]!)[1]!["origins"]!.ToString(Formatting.None));
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Send(client, i % 2 == 0 ? _parallel : _minimal)));
        for (int i = 0; i < results.Length; i += 2)
        {
            Assert.Equal(plan.ToString(Formatting.None), results[i].ToString(Formatting.None));
            Assert.Equal(1, (int)results[i + 1]["taskCount"]!);
        }
    }

    [Theory]
    [InlineData("{'version':1}", 400)]
    [InlineData("{version:1}", 400)]
    [InlineData("{\"version\":01}", 400)]
    [InlineData("{\"tasks\":[{\"configuration\":{\"x\":NaN}}]}", 400)]
    [InlineData("{\"tasks\":[{\"configuration\":{\"x\":[1,,2]}}]}", 400)]
    [InlineData("{", 400)]
    [InlineData("{/*comment*/}", 400)]
    [InlineData("{\"id\":\"a\",}", 400)]
    [InlineData("{\"id\":1}", 400)]
    [InlineData("{\"extra\":1}", 400)]
    [InlineData("{\"Id\":\"a\"}", 400)]
    [InlineData("{\"version\":\"1\"}", 400)]
    [InlineData("{\"id\":\"a\",\"id\":\"b\"}", 400)]
    [InlineData("{\"parameters\":{\"p\":{\"other\":true}}}", 400)]
    [InlineData("{\"schemaVersion\":2}", 422)]
    [InlineData("{\"schemaVersion\":1,\"parameters\":null}", 422)]
    public async Task InvalidDocuments(string json, int status)
    {
        using var client = factory.CreateClient();
        await Send(client, json, status);
    }

    [Theory]
    [InlineData("\"extra\":1", 400)]
    [InlineData("\"configuration\":{\"x\":1,\"x\":2}", 400)]
    [InlineData("\"triggerRule\":0", 400)]
    [InlineData("\"inputs\":{\"x\":{\"source\":\"literal\",\"unknown\":1}}", 400)]
    [InlineData("\"triggerRule\":\"AllSucceeded\"", 422)]
    [InlineData("\"configuration\":null", 422)]
    [InlineData("\"inputs\":null", 422)]
    [InlineData("\"dependsOn\":null", 422)]
    [InlineData("\"dependsOn\":[\"missing\"]", 422)]
    [InlineData("\"inputs\":{\"x\":{\"source\":\"literal\",\"name\":null,\"value\":null}}", 422)]
    [InlineData("\"inputs\":{\"x\":{\"source\":\"parameter\",\"name\":\"absent\"}}", 422)]
    [InlineData("\"inputs\":{\"x\":{\"source\":\"literal\"}}", 422)]
    public async Task InvalidTasks(string property, int status)
    {
        using var client = factory.CreateClient();
        await Send(client, _minimal.Replace("\"type\"", property + ",\"type\""), status, "validate");
    }

    [Fact]
    public async Task CycleAndEscapedPointer()
    {
        using var client = factory.CreateClient();
        var cycle = _parallel.Replace("\"name\":\"A\"", "\"name\":\"A\",\"dependsOn\":[\"z\"]");
        var error = await Send(client, cycle, 422);
        Assert.Equal("GRAPH_CYCLE_DETECTED", (string?)((JArray)error["errors"]!)[0]!["code"]);
        error = await Send(client, _parallel.Replace("\"one\"", "\"a/b~c\""), 422);
        Assert.Equal("/tasks/0/inputs/a~1b~0c", (string?)((JArray)error["errors"]!)[0]!["path"]);
        await Send(client, _minimal.Replace("\"w\"", "\"W\""), 422);
        await Send(client, _minimal, 415, media: "text/plain");
    }

    [Theory]
    [InlineData("Validation:MaxEdges", 422)]
    [InlineData("Validation:MaxTasks", 422)]
    [InlineData("Validation:MaxInputsPerTask", 422)]
    [InlineData("Api:MaxJsonDepth", 400)]
    [InlineData("Api:MaxRequestBodyBytes", 413)]
    public async Task Limits(string setting, int status)
    {
        using var host = factory.WithWebHostBuilder(b => b.UseSetting("FlowEngine:" + setting, "1"));
        using var client = host.CreateClient();
        await Send(client, _parallel, status);
    }

    [Fact]
    public async Task TruncationRequiresAdditionalErrors()
    {
        using var host = factory.WithWebHostBuilder(b => b.UseSetting("FlowEngine:Validation:MaxValidationErrors", "1"));
        using var client = host.CreateClient();
        var one = await Send(client, _minimal.Replace("\"w\"", "\"W\""), 422);
        Assert.False((bool)one["errorsTruncated"]!);
        var many = await Send(client, "{\"schemaVersion\":1}", 422);
        Assert.True((bool)many["errorsTruncated"]!);
        Assert.Single((JArray)many["errors"]!);
    }

    [Fact]
    public async Task OpenApiDescribesWorkflowRoutes()
    {
        using var client = factory.CreateClient();
        using var apiResponse = await client.GetAsync("/openapi/v1.json");
        apiResponse.EnsureSuccessStatusCode();
        var api = JObject.Parse(await apiResponse.Content.ReadAsStringAsync());
        foreach (var route in new[] { "validate", "plan" })
        {
            var post = api["paths"]![_route + route]!["post"]!;
            Assert.NotNull(post["requestBody"]);
            foreach (var code in new[] { "200", "400", "413", "415", "422", "500" })
                Assert.NotNull(post["responses"]![code]);
        }
        Assert.Contains("errorsTruncated", api.ToString(Formatting.None));
    }

    [Theory]
    [InlineData("minimal", 1, 0)]
    [InlineData("parallel", 3, 2)]
    [InlineData("linear", 2, 1)]
    [InlineData("retail-workflow", 6, 5)]
    [InlineData("invalid-cycle", 0, 0)]
    public async Task Examples(string example, int count, int edges)
    {
        using var client = factory.CreateClient();
        var json = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "examples", example + ".json"));
        var plan = await Send(client, json, count == 0 ? 422 : 200);
        if (count == 0) return;
        Assert.Equal(count, (int)plan["taskCount"]!);
        Assert.Equal(edges, (int)plan["edgeCount"]!);
        if (example == "retail-workflow")
        {
            Assert.Equal("""[["extract-inventory","extract-sales"],["merge"],["transform"],["load"],["notify"]]""",
                plan["stages"]!.ToString(Formatting.None));
            Assert.Equal("""["explicit","dataBinding"]""", ((JArray)plan["edges"]!)[4]!["origins"]!.ToString(Formatting.None));
        }
    }

    [Theory]
    [InlineData(8, 413)]
    [InlineData(1024, 200)]
    public async Task UnknownBodyLengthIsBounded(int maximum, int expected)
    {
        using var host = factory.WithWebHostBuilder(b => b.UseSetting("FlowEngine:Api:MaxRequestBodyBytes", maximum.ToString()));
        using var client = host.CreateClient();
        using var content = new UnboundedStringContent(_minimal);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        Assert.Null(content.Headers.ContentLength);
        using var response = await client.PostAsync(_route + "plan", content);
        Assert.Equal(expected, (int)response.StatusCode);
    }

    [Theory]
    [InlineData("MaxRelatedFailures")]
    [InlineData("MaxFailureCodeLength")]
    [InlineData("MaxFailureMessageLength")]
    [InlineData("MaxDependencyFailureDetails")]
    [InlineData("MaxRuntimeJsonDepth")]
    [InlineData("Artifacts:MaxTotalArtifactBytes")]
    [InlineData("Artifacts:TransferBufferBytes")]
    public void InvalidRuntimeLimitsFailAtStartup(string setting)
    {
        using var host = factory.WithWebHostBuilder(b => b.UseSetting("Execution:" + setting, "0"));
        Assert.Throws<Microsoft.Extensions.Options.OptionsValidationException>(() => host.CreateClient());
    }

    [Fact]
    public void InvalidLimitsFailAtStartup()
    {
        using var host = factory.WithWebHostBuilder(b => b.UseSetting("FlowEngine:Validation:MaxTasks", "0"));
        Assert.Throws<Microsoft.Extensions.Options.OptionsValidationException>(() => host.CreateClient());
    }

    [Fact]
    public async Task ParameterLimitPrecedesDefaultValidation()
    {
        using var host = factory.WithWebHostBuilder(b => b.UseSetting("FlowEngine:Validation:MaxParameters", "1"));
        using var client = host.CreateClient();
        var result = await Send(client, _parallel.Replace("\"p\":", "\"other\":{},\"p\":"), 422);
        Assert.Equal("WORKFLOW_LIMIT_EXCEEDED", (string?)((JArray)result["errors"]!)[0]!["code"]);
    }

    private sealed class UnboundedStringContent(string text) : HttpContent
    {
        private readonly byte[] _bytes = Encoding.UTF8.GetBytes(text);

        protected override Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context) =>
            stream.WriteAsync(_bytes).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
