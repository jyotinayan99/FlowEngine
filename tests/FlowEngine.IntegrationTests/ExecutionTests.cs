using System.Threading.Channels;
using FlowEngine.Application.Execution;
using FlowEngine.Application.Workflows;
using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Validation;
using FlowEngine.Domain.Workflows;
using FlowEngine.Engine.Execution;
using FlowEngine.Engine.Planning;
using FlowEngine.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using T = FlowEngine.Domain.Execution.TaskExecutionStatus;
using W = FlowEngine.Domain.Execution.WorkflowExecutionStatus;

namespace FlowEngine.IntegrationTests;

public sealed class ExecutionTests : IAsyncDisposable
{
    private readonly Channel<TaskExecutionContext> _started = Channel.CreateUnbounded<TaskExecutionContext>();
    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ServiceProvider _provider;
    private readonly ExecutionManager _manager;
    private int _disposed;
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

    public ExecutionTests()
    {
        _provider = new ServiceCollection().AddSingleton(this).AddFlowEngineTasks(t => t.Register<Handler>("test.run")).BuildServiceProvider(true);
        _manager = Start(new DagWorkflowPlanner());
    }
    private ExecutionManager Start(IWorkflowPlanner planner, int workers = 2, int capacity = 1, TimeProvider? clock = null)
    {
        var manager = new ExecutionManager(planner, new() { MaxConcurrentWorkflows = workers, MaxQueuedWorkflows = capacity },
            clock ?? TimeProvider.System, new RuntimeInputs(), _provider.GetRequiredService<IHandlerRegistry>(), (_, _) => { });
        manager.Start();
        return manager;
    }
    public async ValueTask DisposeAsync()
    {
        _release.TrySetResult();
        await _manager.StopAsync().WaitAsync(_timeout);
        await _provider.DisposeAsync();
    }
    private sealed record Config(string? Mode);
    private sealed class Handler(ExecutionTests owner) : TaskHandler<Config>, IAsyncDisposable
    {
        protected override bool IsValid(Config configuration) => configuration.Mode != null;
        protected override async Task<TaskExecutionResult> ExecuteAsync(Config configuration, TaskExecutionContext context, CancellationToken cancellationToken)
        {
            owner._started.Writer.TryWrite(context);
            switch (configuration.Mode)
            {
                case "wait": await owner._release.Task.WaitAsync(cancellationToken); break;
                case "late":
                    try { await owner._release.Task.WaitAsync(cancellationToken); }
                    catch (OperationCanceledException) { await owner._release.Task; }
                    return TaskExecutionResult.Fail("late", "Late failure");
                case "fail": return TaskExecutionResult.Fail("expected", "Expected failure");
                case "throw": throw new Exception("secret");
                case "cancel": throw new OperationCanceledException();
            }
            var data = new JObject { ["name"] = context.TaskId };
            var result = TaskExecutionResult.Success(new Dictionary<string, JToken> { { "data", data } });
            data.RemoveAll();
            return result;
        }
        public ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref owner._disposed);
            return ValueTask.CompletedTask;
        }
    }
    private static WorkflowTask Node(string id, string mode = "ok", string[]? parents = null, bool completed = false, InputBinding? input = null) =>
        WorkflowTask.Create(id, id, mode == "unknown" ? "test.missing" : "test.run", [.. parents ?? []],
            mode == "invalid" ? new JObject() : new JObject { { "Mode", mode } },
            input == null ? new Dictionary<string, InputBinding>() : new Dictionary<string, InputBinding> { { "arg", input } },
            completed ? TriggerRule.AllCompleted : TriggerRule.AllSucceeded).Value;
    private static WorkflowDefinition Flow(params WorkflowTask[] tasks) =>
        WorkflowDefinition.Create("w", "W", 1, [.. tasks], new Dictionary<string, WorkflowParameterDefinition>()).Value;
    private Task<TaskExecutionContext> Started() => _started.Reader.ReadAsync().AsTask().WaitAsync(_timeout);

    [Theory]
    [InlineData("unknown", "unknown_handler", 0)]
    [InlineData("invalid", "invalid_configuration", 1)]
    [InlineData("throw", "handler_error", 1)]
    [InlineData("cancel", "handler_error", 1)]
    [InlineData("fail", "expected", 1)]
    public async Task FailuresAreControlled(string mode, string code, int count)
    {
        var state = await _manager.Submit(Flow(Node("a", mode))).Value.Completion.WaitAsync(_timeout);
        Assert.Equal(W.Failed, state.Status);
        Assert.Equal(code, state.Failure!.Code);
        Assert.DoesNotContain("secret", state.Failure.Message);
        Assert.Equal(count, state.Tasks["a"].Attempts.Length);
        Assert.Equal(count, _disposed);
    }

    [Fact]
    public async Task BranchesAndBindings()
    {
        var flow = Flow(Node("a", "fail"), Node("b", "wait"), Node("c", "ok", ["a", "b"]),
            Node("d", "ok", ["c"], true), Node("e", "ok", ["d"], true, TaskOutputBinding.Create("d", "data").Value),
            Node("z", input: LiteralBinding.Create(new JObject { { "x", 1 } }).Value));
        var handle = _manager.Submit(flow).Value;
        Assert.Equal("a", (await Started()).TaskId);
        Assert.Equal("b", (await Started()).TaskId);
        var before = handle.Snapshot;
        Assert.Equal(T.Pending, before.Tasks["c"].Status);
        Assert.Equal(T.Ready, before.Tasks["z"].Status);
        Assert.False(_started.Reader.TryRead(out _));
        _release.SetResult();
        var final = await handle.Completion.WaitAsync(_timeout);
        Assert.Equal(W.Failed, final.Status);
        Assert.Equal(T.Blocked, final.Tasks["c"].Status);
        Assert.Empty(final.Tasks["c"].Attempts);
        Assert.Equal(T.Succeeded, final.Tasks["e"].Status);
        Assert.Single(final.Tasks["e"].Attempts);
        Assert.Equal("d", (await Started()).TaskId);
        Assert.Equal("d", (string?)(await Started()).Inputs.Read()["arg"]["name"]);
        var values = (await Started()).Inputs;
        values.Read()["arg"]["x"] = 2;
        Assert.Equal(1, (int)values.Read()["arg"]["x"]!);
        var outputs = final.Tasks["z"].Outputs!;
        outputs.Read()["data"]["name"] = "changed";
        Assert.Equal("z", (string?)outputs.Read()["data"]["name"]);
        Assert.Equal(5, _disposed);
        Assert.Equal(T.Pending, before.Tasks["c"].Status);
    }

    [Fact]
    public async Task CapacityCancellationAndIsolation()
    {
        var flow = Flow(Node("a", "wait"), Node("b", "ok", ["a"]));
        var first = _manager.Submit(flow).Value;
        var a = await Started();
        var second = _manager.Submit(flow).Value;
        var b = await Started();
        Assert.NotEqual(a.TaskExecutionId, b.TaskExecutionId);
        Assert.NotEqual(a.AttemptId, b.AttemptId);
        var queued = _manager.Submit(flow).Value;
        Assert.Equal(W.Pending, queued.Snapshot.Status);
        Assert.Equal("queue_full", _manager.Submit(flow).Errors.Single().Code);
        Assert.True(_manager.Cancel(queued.Snapshot.ExecutionId));
        Assert.Null((await queued.Completion).StartedAtUtc);
        Assert.False(_manager.Cancel(queued.Snapshot.ExecutionId));
        var replacement = _manager.Submit(flow).Value;
        Assert.True(_manager.Cancel(a.WorkflowExecutionId));
        Assert.Equal(W.Cancelled, (await first.Completion.WaitAsync(_timeout)).Status);
        Assert.Equal(replacement.Snapshot.ExecutionId, (await Started()).WorkflowExecutionId);
        _release.SetResult();
        Assert.Equal(W.Succeeded, (await second.Completion.WaitAsync(_timeout)).Status);
        Assert.Equal(W.Succeeded, (await replacement.Completion.WaitAsync(_timeout)).Status);
    }

    [Fact]
    public async Task ShutdownDrainsQueueAndFailureWins()
    {
        var first = _manager.Submit(Flow(Node("a", "late"))).Value;
        var id = (await Started()).WorkflowExecutionId;
        var flow = Flow(Node("b", "wait"));
        var second = _manager.Submit(flow).Value;
        await Started();
        var pending = _manager.Submit(flow).Value;
        Assert.True(_manager.Cancel(id));
        Assert.True(_manager.Cancel(id));
        Assert.Equal(W.Cancelling, first.Snapshot.Status);
        var stopping = _manager.StopAsync();
        Assert.True(_manager.Submit(flow).IsFailure);
        _release.SetResult();
        await stopping.WaitAsync(_timeout);
        Assert.Equal(W.Failed, (await first.Completion).Status);
        Assert.Equal(W.Cancelled, (await second.Completion).Status);
        Assert.Equal(W.Cancelled, (await pending.Completion).Status);
        Assert.Equal(2, _disposed);
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch;
    }

    [Fact]
    public async Task FifoResumesAfterFailureAndIgnoresSubmitterCancellation()
    {
        var manager = Start(new DagWorkflowPlanner(), 1, 2, new FixedClock());
        try
        {
            using var request = new CancellationTokenSource();
            var first = manager.Submit(Flow(Node("a", "late")), request.Token).Value;
            await Started();
            request.Cancel();
            Assert.Equal(W.Running, first.Snapshot.Status);
            var second = manager.Submit(Flow(Node("b"))).Value;
            var third = manager.Submit(Flow(Node("c"))).Value;
            _release.SetResult();
            Assert.Equal(W.Failed, (await first.Completion.WaitAsync(_timeout)).Status);
            Assert.Equal("b", (await Started()).TaskId);
            Assert.Equal("c", (await Started()).TaskId);
            var final = await third.Completion.WaitAsync(_timeout);
            Assert.Equal(W.Succeeded, (await second.Completion).Status);
            Assert.Equal(DateTimeOffset.UnixEpoch, final.CreatedAtUtc);
            Assert.Equal(final.CreatedAtUtc, final.Tasks["c"].Attempts.Single().StartedAtUtc);
            Assert.Equal(final.CreatedAtUtc, final.CompletedAtUtc);
        }
        finally
        {
            _release.TrySetResult();
            await manager.StopAsync();
        }
    }

    private sealed class BrokenPlanner : IWorkflowPlanner
    {
        public Result<ExecutionPlan> Plan(WorkflowDefinition workflow, CancellationToken cancellationToken = default) =>
            Result<ExecutionPlan>.Success(new DagWorkflowPlanner().Plan(workflow).Value with { RootTasks = [] });
    }

    [Fact]
    public async Task MissingRootsFailWithoutHanging()
    {
        var manager = Start(new BrokenPlanner());
        try
        {
            var run = await manager.Submit(Flow(Node("a"))).Value.Completion.WaitAsync(_timeout);
            Assert.Equal("execution_invariant", run.Failure!.Code);
            Assert.Equal(FailureStage.Scheduling, run.Failure.Stage);
            Assert.Equal(FailureCategory.EngineInvariant, run.Failure.Category);
        }
        finally { await manager.StopAsync(); }
    }

    [Fact]
    public void InvalidAndDuplicateRegistrationsFail()
    {
        var services = new ServiceCollection();
        Assert.Throws<ArgumentException>(() => services.AddFlowEngineTasks(t => t.Register<Handler>("BAD")));
        services.AddFlowEngineTasks(t => t.Register<Handler>("test.run"));
        Assert.Throws<InvalidOperationException>(() => services.AddFlowEngineTasks(t => t.Register<Handler>("test.run")));
    }
}
