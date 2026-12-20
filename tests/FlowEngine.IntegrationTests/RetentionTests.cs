using FlowEngine.Application.Execution;
using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Workflows;
using FlowEngine.Engine.Execution;
using FlowEngine.Engine.Planning;
using FlowEngine.Infrastructure;
using Newtonsoft.Json.Linq;
using T = FlowEngine.Domain.Execution.TaskExecutionStatus;
using W = FlowEngine.Domain.Execution.WorkflowExecutionStatus;

namespace FlowEngine.IntegrationTests;

public sealed partial class RuntimeTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static async Task<Stream> Read(TaskExecutionContext c)
    {
        Assert.True(ArtifactReference.TryParse(c.Inputs.Read()["x"], out var id));
        return (await c.Artifacts.OpenReadAsync(c.Artifacts.Resolve(id).Value)).Value;
    }

    [Fact]
    public async Task TransformEvictRetryAndRestart()
    {
        var clock = new Clock();
        var store = Storage();
        var logs = new System.Collections.Concurrent.ConcurrentBag<(Guid, string)>();
        Start(new() { MaxConcurrentWorkflows = 1 }, store, clock, new() { MaxCompletedArtifactExecutions = 1 },
            (id, code) => logs.Add((id, code)));
        _execute = async (c, _) =>
        {
            if (c.TaskId == "a") return Output((await Write(c, 1, 2)).ToJson());
            await using var source = await Read(c);
            if (c.TaskId == "b")
            {
                var transformed = (byte)(source.ReadByte() + source.ReadByte());
                return Output((await Write(c, transformed)).ToJson());
            }
            Assert.Equal(3, source.ReadByte());
            return TaskExecutionResult.Success();
        };
        var flow = Flow(Node("a"), Node("b", From("a")), Node("c", From("b")));
        var first = await Run(flow);
        Assert.Equal(W.Succeeded, first.Status);
        Assert.Equal(2, _root!.GetFiles("*.artifact").Length);
        var second = await Run(flow);
        Assert.Equal(W.Succeeded, second.Status);
        _execute = (_, _) => Task.FromResult(TaskExecutionResult.Success());
        await Run(Flow(Node("a"))); // Single worker has drained any count eviction.
        Assert.Empty(_root.GetFiles($"{first.ExecutionId:N}.*"));
        Assert.Equal(2, _root.GetFiles($"{second.ExecutionId:N}.*").Length);
        Assert.True(ArtifactReference.TryParse(second.Tasks["a"].Outputs!.Read()["x"], out var artifact));
        var key = new ArtifactKey(second.ExecutionId, artifact);
        var lease = store.OpenRead(key).Value;
        clock.Now += TimeSpan.FromMinutes(59);
        _manager.Retention!.Sweep();
        Assert.Equal(2, _root.GetFiles("*.artifact").Length);
        clock.Now += TimeSpan.FromMinutes(1);
        _manager.Retention.Sweep();
        Assert.Single(_root.GetFiles("*.artifact"));
        Assert.Contains((second.ExecutionId, $"artifact_cleanup_failed:{artifact}"), logs);
        Assert.True(store.OpenRead(key).IsFailure);
        await lease.DisposeAsync();
        _manager.Retention.Sweep();
        Assert.Empty(_root.GetFiles("*.artifact"));
        Assert.Equal(W.Succeeded, second.Status);
        Assert.NotNull(second.Tasks["a"].Outputs);
        await _manager.StopAsync();
        using var restarted = new FileSystemArtifactStore(new() { Root = _root.FullName });
        restarted.Initialize();
    }

    [Fact]
    public async Task ConcurrentRunsAndActiveFilesAreIsolated()
    {
        var clock = new Clock();
        Start(store: Storage(), clock: clock);
        TaskCompletionSource active = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ArtifactReference? other = null;
        _execute = async (c, token) =>
        {
            if (c.TaskId == "a")
            {
                var value = (byte)c.Inputs.Read()["x"];
                var created = await Write(c, value);
                if (value == 1) other = created;
                return Output(created.ToJson());
            }
            if ((int)c.Inputs.Read()["y"] == 1)
            {
                active.SetResult();
                await release.Task.WaitAsync(token);
            }
            else Assert.True((await c.Artifacts.OpenReadAsync(other!)).IsFailure);
            await using var stream = await Read(c);
            return Output(stream.ReadByte());
        };
        var flow = Flow(Node("a", Param()), Node("b", From("a"), Param()));
        var one = Run(flow, Values(1));
        await active.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var two = await Run(flow, Values(2));
        Assert.Equal(2, (int)two.Tasks["b"].Outputs!.Read()["x"]);
        clock.Now += TimeSpan.FromHours(2);
        _manager.Retention!.Sweep();
        Assert.Single(_root!.GetFiles("*.artifact"));
        release.SetResult();
        Assert.Equal(1, (int)(await one).Tasks["b"].Outputs!.Read()["x"]);
    }

    [Fact]
    public async Task FailedBranchPreservesIndependentArtifact()
    {
        Start(store: Storage());
        _execute = async (c, _) => c.TaskId == "a" ? TaskExecutionResult.Fail("failed", "Failure")
            : Output((await Write(c, 3)).ToJson());
        var result = await Run(Flow(Node("a"), Node("b", From("a")), Node("c", From("a"), always: true), Node("d")));
        Assert.Equal(W.Failed, result.Status);
        Assert.Equal(T.Blocked, result.Tasks["b"].Status);
        Assert.Equal("task_output_unavailable", result.Tasks["c"].Failure!.Code);
        Assert.Empty(result.Tasks["c"].Attempts);
        Assert.NotNull(result.Tasks["d"].Outputs);
        Assert.Single(_root!.GetFiles("*.artifact"));
    }

    [Fact]
    public async Task CancelStreamingAndRecover()
    {
        Start(new() { MaxConcurrentWorkflows = 1 }, Storage());
        using var source = new ControlledStream();
        _execute = async (c, _) => Output((await c.Artifacts.CreateAsync(source, _metadata)).Value.ToJson());
        var flow = Flow(Node("a"));
        var handle = _manager.Submit(flow).Value;
        await source.Waiting.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(_manager.Cancel(handle.Snapshot.ExecutionId));
        var cancelled = await handle.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(W.Cancelled, cancelled.Status);
        Assert.Null(cancelled.Tasks["a"].Outputs);
        Assert.Empty(_root!.GetFiles("*.staging"));
        _execute = async (c, _) => Output((await Write(c, 1)).ToJson());
        Assert.Equal(W.Succeeded, (await Run(flow)).Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancellationDuringPublication(bool fail)
    {
        Start(store: Storage());
        _execute = async (c, _) =>
        {
            var x = await Write(c, 1);
            var y = await Write(c, 2);
            _cleanup = () =>
            {
                Assert.True(_manager.Cancel(c.WorkflowExecutionId));
                if (fail) throw new IOException();
            };
            return TaskExecutionResult.Success(new Dictionary<string, JToken> { ["x"] = x.ToJson(), ["y"] = y.ToJson() });
        };
        var result = await Run(Flow(Node("a")));
        Assert.Equal(fail ? W.Failed : W.Cancelled, result.Status);
        Assert.Equal(fail ? T.Failed : T.Succeeded, result.Tasks["a"].Status);
        Assert.Equal(fail ? 0 : 2, result.Tasks["a"].Outputs?.Read().Count ?? 0);
        Assert.Equal(fail ? 0 : 2, _root!.GetFiles("*.artifact").Length);
        Assert.Empty(_root.GetFiles("*.staging"));
    }
}
