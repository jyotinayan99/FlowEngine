using FlowEngine.Application.Execution;
using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Workflows;
using Newtonsoft.Json.Linq;

namespace FlowEngine.IntegrationTests;

public sealed partial class RuntimeTests
{
    [Fact]
    public async Task FirstObservedFailureAndDirectParents()
    {
        Start(new() { MaxDependencyFailureDetails = 1 });
        _execute = (c, _) => Task.FromResult(TaskExecutionResult.Fail("execution_invariant", c.TaskId,
            FailureCategory.Infrastructure, FailureRecoverability.Transient));
        var join = WorkflowTask.Create("join", "Join", "test.run", ["z", "b"], new JObject(), new Dictionary<string, InputBinding>()).Value;
        var result = await Run(Flow(Node("b"), Node("z"), join, Node("a", From("join")), Node("c", From("z"), always: true)));
        Assert.Equal("b", result.Failure!.SourceTaskId);
        Assert.Equal(FailureCategory.Infrastructure, result.Failure.Category);
        Assert.Equal(FailureRecoverability.Transient, result.Failure.Recoverability);
        Assert.Single(result.Tasks["b"].Attempts);
        var blocked = result.Tasks["join"];
        Assert.Empty(blocked.Attempts);
        Assert.Equal(2, blocked.Failure!.UnsuccessfulPredecessorCount);
        Assert.True(blocked.Failure.DependenciesTruncated);
        Assert.Equal(new DependencyFailure("b", TaskExecutionStatus.Failed), Assert.Single(blocked.Failure.Dependencies));
        Assert.Equal(new DependencyFailure("join", TaskExecutionStatus.Blocked), Assert.Single(result.Tasks["a"].Failure!.Dependencies));
        Assert.Equal(3, result.Summary.Failed);
        Assert.Equal(2, result.Summary.Blocked);
        Assert.Equal(5, result.Summary.Total);
        Assert.Equal(0, result.Summary.Running);
    }

    [Fact]
    public async Task CleanupIsSecondaryAndUnicodeIsBounded()
    {
        Start(new() { MaxFailureMessageLength = 2, MaxFailureCodeLength = 3 });
        _cleanup = () => throw new IOException("secret");
        _execute = (_, _) => Task.FromResult(TaskExecutionResult.Fail("abc", "a😀z"));
        var result = await Run(Flow(Node("a")));
        Assert.Equal("a", result.Failure!.Message);
        Assert.Equal(FailureStage.HandlerCleanup, Assert.Single(result.Failure.RelatedFailures).Stage);
        _cleanup = null;
        _execute = (_, _) => Task.FromResult(TaskExecutionResult.Fail("abcd", "test"));
        Assert.Equal("invalid_result", (await Run(Flow(Node("a")))).Failure!.Code);
    }

    [Fact]
    public async Task ObservedOrderWinsOverLexicalOrder()
    {
        Start(new() { MaxConcurrentWorkflows = 1 });
        var later = WorkflowTask.Create("a", "A", "test.run", ["z"], new JObject(),
            new Dictionary<string, InputBinding>(), TriggerRule.AllCompleted).Value;
        _execute = (c, _) => Task.FromResult(TaskExecutionResult.Fail("execution_invariant", c.TaskId));
        var final = await Run(Flow(Node("z"), later));
        Assert.Equal("z", final.Failure!.SourceTaskId);
        Assert.Equal(FailureCategory.HandlerExecution, final.Failure.Category);
        Assert.Equal("a", final.Tasks["a"].Failure!.Message);
        Assert.Equal(2, final.Summary.Failed);
        Assert.Null(_manager.FatalFailure);
    }

    [Fact]
    public async Task ExactLimitAndOverflowAreDistinct()
    {
        _manager = new(new FlowEngine.Engine.Planning.DagWorkflowPlanner(), new(), TimeProvider.System,
            new FlowEngine.Engine.Execution.RuntimeInputs(), this, (_, _) => { }, new() { MaxValidationErrors = 1 });
        _manager.Start();
        var one = await Run(Flow(Node("a", Param("y"))));
        Assert.False(one.Failure!.ErrorsTruncated);
        Assert.Equal(FailureStage.InputResolution, one.Failure.Stage);
        var rejected = _manager.Submit(new WorkflowExecutionRequest(Flow(Node("a")), Values("bad")));
        Assert.Equal(FailureCategory.Validation, rejected.Diagnostic!.Category);
        Assert.Equal(FailureStage.Submission, rejected.Diagnostic.Stage);
        Assert.False(rejected.ErrorsTruncated);
        var many = new JsonValues(new Dictionary<string, JToken> { ["x"] = "bad", ["unknown"] = false });
        var overflow = _manager.Submit(new WorkflowExecutionRequest(Flow(Node("a")), many));
        Assert.True(overflow.ErrorsTruncated);
        Assert.Equal("parameter_unknown", Assert.Single(overflow.Errors).Code);
    }
}
