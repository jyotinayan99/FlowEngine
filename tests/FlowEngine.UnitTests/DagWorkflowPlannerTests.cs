using System.Collections.Immutable;
using System.Diagnostics;
using FlowEngine.Application.Workflows;
using FlowEngine.Domain.Validation;
using FlowEngine.Domain.Workflows;
using FlowEngine.Engine.Planning;
using Newtonsoft.Json.Linq;
using Xunit.Abstractions;

namespace FlowEngine.UnitTests;

public sealed class DagWorkflowPlannerTests(ITestOutputHelper output)
{
    private static readonly JObject _empty = JObject.Parse("{}");
    private readonly DagWorkflowPlanner _planner = new();
    private static WorkflowTask TaskOf(string id, params string[] dependencies) =>
        WorkflowTask.Create(id, id, "core.noop", [.. dependencies], _empty, new Dictionary<string, InputBinding>()).Value;
    private static Result<WorkflowDefinition> Workflow(params WorkflowTask[] tasks) =>
        WorkflowDefinition.Create("test", "Test", 1, [.. tasks], new Dictionary<string, WorkflowParameterDefinition>());

    [Fact]
    public void FactoriesRejectInvalidWorkflowsAndDependencies()
    {
        Assert.True(Workflow().IsFailure);
        Assert.True(Workflow(TaskOf("a"), TaskOf("a")).IsFailure);
        var invalid = WorkflowDefinition.Create("BAD", "", 0, default, null);
        Assert.Equal(5, invalid.Errors.Length);
        var task = WorkflowTask.Create("a", " ", "invalid", ["a", "b", "b"], _empty, null, (TriggerRule)99);
        Assert.Equal(6, task.Errors.Length);
        Assert.Contains(task.Errors, e => e.Code == ValidationErrorCodes.DependencyDuplicate);
        Assert.Contains(task.Errors, e => e.Code == ValidationErrorCodes.DependencySelfReference);
        Assert.True(WorkflowTask.Create("a", "A", "core.noop", default, _empty, new Dictionary<string, InputBinding>()).IsFailure);
        Assert.True(LiteralBinding.Create(default).IsFailure);
        Assert.True(ParameterBinding.Create("A").IsFailure);
        Assert.Equal(2, TaskOutputBinding.Create("", "B").Errors.Length);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("false")]
    public void ConfigurationRequiresObject(string json) =>
        Assert.True(WorkflowTask.Create("a", "A", "core.noop", [], JToken.Parse(json), new Dictionary<string, InputBinding>()).IsFailure);

    [Theory]
    [InlineData(WorkflowParameterType.Integer, "9223372036854775807", "9223372036854775808")]
    [InlineData(WorkflowParameterType.Integer, "-9223372036854775808", "1.5")]
    [InlineData(WorkflowParameterType.Number, "1.5", "1e999")]
    [InlineData(WorkflowParameterType.Number, "0", "\"1\"")]
    [InlineData(WorkflowParameterType.String, "\"abc\"", "null")]
    [InlineData(WorkflowParameterType.Array, "[]", "{}")]
    [InlineData(WorkflowParameterType.Object, "{}", "[]")]
    [InlineData(WorkflowParameterType.Boolean, "true", "1")]
    public void DefaultsAreStrict(WorkflowParameterType type, string valid, string invalid)
    {
        Assert.True(WorkflowParameterDefinition.Create(type, false, JToken.Parse(valid)).IsSuccess);
        Assert.True(WorkflowParameterDefinition.Create(type, true, JToken.Parse(valid)).IsFailure);
        Assert.True(WorkflowParameterDefinition.Create(type, false, JToken.Parse(invalid)).IsFailure);
        Assert.True(WorkflowParameterDefinition.Create((WorkflowParameterType)99).IsFailure);
    }

    [Fact]
    public void DomainOwnsJsonAndCollections()
    {
        var doc = JObject.Parse("{\"count\":2}");
        var inputs = new Dictionary<string, InputBinding> { ["data"] = LiteralBinding.Create(doc).Value };
        var parameters = new Dictionary<string, WorkflowParameterDefinition>
        {
            ["p"] = WorkflowParameterDefinition.Create(WorkflowParameterType.Object, false, doc).Value
        };
        var task = WorkflowTask.Create("a", "A", "core.noop", [], doc, inputs).Value;
        var workflow = WorkflowDefinition.Create("w", "W", 1, [task], parameters).Value;
        doc["count"] = 3;
        task.Configuration["count"] = 4;
        ((LiteralBinding)task.Inputs["data"]).Value["count"] = 5;
        workflow.Parameters["p"].Default!["count"] = 6;
        inputs.Clear();
        parameters.Clear();
        Assert.Equal(2, Convert.ToInt32(((JValue)task.Configuration["count"]!).Value));
        Assert.Equal(2, Convert.ToInt32(((JValue)((LiteralBinding)task.Inputs["data"]).Value["count"]!).Value));
        Assert.Equal(2, Convert.ToInt32(((JValue)workflow.Parameters["p"].Default!["count"]!).Value));
    }

    [Fact]
    public void GlobalOrderAndStagesDiffer()
    {
        var workflow = Workflow(TaskOf("z"), TaskOf("b", "a"), TaskOf("a"), TaskOf("c", "a"), TaskOf("d", "b", "c")).Value;
        var plan = _planner.Plan(workflow).Value;
        Assert.Equal(["a", "b", "c", "d", "z"], plan.TopologicalOrder.ToArray());
        Assert.Equal(["a", "z"], plan.Stages[0].ToArray());
        Assert.Equal(["b", "c"], plan.Stages[1].ToArray());
        Assert.Equal("d", Assert.Single(plan.Stages[2]));
        Assert.Equal(["d", "z"], plan.TerminalTasks.ToArray());
        Assert.Empty(plan.Dependents["z"]);
        Assert.Equal(2, plan.Dependencies["d"].Length);
        Assert.True(new DagWorkflowPlanner(new() { MaxEdges = 3 }).Plan(workflow).IsFailure);
        Assert.Throws<OperationCanceledException>(() => _planner.Plan(workflow, new CancellationToken(true)));
    }

    [Fact]
    public void ReferencesAndCycles()
    {
        var inputs = new Dictionary<string, InputBinding>
        {
            ["x"] = TaskOutputBinding.Create("b", "data").Value,
            ["y"] = TaskOutputBinding.Create("b", "other").Value
        };
        var a = WorkflowTask.Create("a", "A", "core.noop", ["b"], _empty, inputs).Value;
        var edge = Assert.Single(new DagWorkflowPlanner(new() { MaxEdges = 1 }).Plan(Workflow(a, TaskOf("b")).Value).Value.Edges);
        Assert.Equal(DependencyOrigin.Both, edge.Origins);
        Assert.Equal(3, _planner.Plan(Workflow(a).Value).Errors.Length);
        var inferred = WorkflowTask.Create("a", "A", "core.noop", [], _empty, inputs).Value;
        var cycle = _planner.Plan(Workflow(inferred, TaskOf("b", "a"), TaskOf("down", "b")).Value);
        Assert.Contains("a -> b -> a", Assert.Single(cycle.Errors).Message);
        Assert.DoesNotContain("down", cycle.Errors[0].Message);
        Assert.True(WorkflowTask.Create("b", "B", "core.noop", [], _empty, inputs).IsFailure);
    }

    [Theory]
    [InlineData("chain")]
    [InlineData("independent")]
    [InlineData("fan-out")]
    [InlineData("fan-in")]
    [InlineData("layered")]
    [InlineData("cycle")]
    public void LargeGraphs(string shape)
    {
        const int count = 10000;
        string Id(int i) => $"t{i}";
        string[] Parents(int i) => shape switch
        {
            "chain" when i > 0 => [Id(i - 1)],
            "cycle" => [Id((i + count - 1) % count)],
            "fan-out" when i > 0 => [Id(0)],
            "fan-in" when i == count - 1 => Enumerable.Range(0, i).Select(Id).ToArray(),
            "layered" when i >= 10 => Enumerable.Range((i / 10 - 1) * 10, 10).Select(Id).ToArray(),
            _ => []
        };
        var workflow = Workflow(Enumerable.Range(0, count).Select(i => TaskOf(Id(i), Parents(i))).ToArray()).Value;
        long before = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        var result = _planner.Plan(workflow);
        var elapsed = Stopwatch.GetElapsedTime(start);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        int edges = workflow.Tasks.Sum(t => t.DependsOn.Length);
        output.WriteLine($"{shape} {count} {edges} {elapsed.TotalMilliseconds:F2} ms {bytes} bytes");
        if (shape == "cycle")
        {
            Assert.Equal(ValidationErrorCodes.GraphCycleDetected, Assert.Single(result.Errors).Code);
            return;
        }
        var plan = result.Value;
        Assert.Equal(edges, plan.Edges.Length);
        var positions = plan.TopologicalOrder.Index().ToDictionary(p => p.Item, p => p.Index);
        Assert.Equal(count, positions.Count);
        Assert.All(plan.Edges, edge => Assert.True(positions[edge.Source] < positions[edge.Target]));
    }
}
