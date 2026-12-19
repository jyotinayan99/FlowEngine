using FlowEngine.Domain.Workflows;
using FlowEngine.Engine.Execution;
using FlowEngine.Engine.Planning;
using Newtonsoft.Json.Linq;
using T = FlowEngine.Domain.Execution.TaskExecutionStatus;

namespace FlowEngine.UnitTests;

public class SchedulerTests
{
    private static WorkflowTask Node(string id, string[] parents, TriggerRule trigger = TriggerRule.AllSucceeded,
        Dictionary<string, InputBinding>? inputs = null) => WorkflowTask.Create(id, id, "test.run", [.. parents], new JObject(), inputs ?? new(), trigger).Value;
    private static DependencyScheduler Schedule(Dictionary<string, T> states, params WorkflowTask[] tasks)
    {
        var workflow = WorkflowDefinition.Create("w", "W", 1, [.. tasks], new Dictionary<string, WorkflowParameterDefinition>()).Value;
        return new(new DagWorkflowPlanner().Plan(workflow).Value, tasks.ToDictionary(t => t.Id), (id, state) => states[id] = state);
    }
    [Fact]
    public void InconsistentViewsAreRejectedBeforeReadiness()
    {
        WorkflowTask[] tasks = [Node("a", []), Node("b", ["a"]), Node("c", ["b"])];
        var workflow = WorkflowDefinition.Create("w", "W", 1, [.. tasks], new Dictionary<string, WorkflowParameterDefinition>()).Value;
        var plan = new DagWorkflowPlanner().Plan(workflow).Value;
        var transitions = 0;
        foreach (var invalid in new[] {
            plan with { RootTasks = ["a", "a"] },
            plan with { RootTasks = ["b"] },
            plan with { TerminalTasks = ["a"] },
            plan with { TopologicalOrder = ["b", "a", "c"] },
            plan with { Dependencies = plan.Dependencies.SetItem("c", ["a"]) },
            plan with { Dependents = plan.Dependents.SetItem("a", ["b", "b"]) },
            plan with { Edges = [plan.Edges[0], plan.Edges[0]] }
        })
            Assert.Throws<InvalidOperationException>(() => new DependencyScheduler(invalid, tasks.ToDictionary(t => t.Id), (_, _) => transitions++));
        Assert.Equal(0, transitions);
    }

    [Fact]
    public void EarlyAndDuplicateTerminalEventsCannotReleaseChildren()
    {
        var scheduler = Schedule(new(), Node("a", []), Node("b", ["a"]));
        Assert.Throws<InvalidOperationException>(() => scheduler.Notify("b", T.Succeeded));
        Assert.Equal("a", scheduler.Next());
        scheduler.Notify("a", T.Succeeded);
        scheduler.Notify("a", T.Failed);
        Assert.Equal("b", scheduler.Next());
        Assert.Throws<InvalidOperationException>(() => scheduler.Next());
        Assert.False(scheduler.Complete);
    }

    [Fact]
    public void WaitsForBothParentsAndIgnoresDuplicates()
    {
        Dictionary<string, T> states = new();
        var queue = Schedule(states, Node("b", []), Node("a", []), Node("c", ["a", "b"]), Node("d", ["c"], TriggerRule.AllCompleted));
        Assert.Equal("a", queue.Next());
        queue.Notify("a", T.Failed);
        queue.Notify("a", T.Failed);
        Assert.False(states.ContainsKey("c"));
        Assert.Equal("b", queue.Next());
        queue.Notify("b", T.Succeeded);
        Assert.Equal(T.Blocked, states["c"]);
        Assert.Equal("d", queue.Next());
        queue.Notify("d", T.Succeeded);
        Assert.True(queue.Complete);
    }
    [Fact]
    public void DiamondMergesRepeatedBindingsAndReprioritizes()
    {
        var output = TaskOutputBinding.Create("a", "value").Value;
        var queue = Schedule(new(), Node("z", []), Node("a", []), Node("b", ["a"], inputs: new() { { "x", output }, { "y", output } }),
            Node("c", ["a"]), Node("d", ["b", "c"]));
        foreach (var id in new[] { "a", "b", "c", "d", "z" })
        {
            Assert.Equal(id, queue.Next());
            queue.Notify(id, T.Succeeded);
        }
        Assert.True(queue.Complete);
    }
    [Fact]
    public void DeepBlockingIsIterative()
    {
        var queue = Schedule(new(), Enumerable.Range(0, 1000).Select(i => Node("n" + i, i == 0 ? [] : ["n" + (i - 1)])).ToArray());
        queue.Notify(queue.Next(), T.Failed);
        Assert.True(queue.Complete);
    }
}
