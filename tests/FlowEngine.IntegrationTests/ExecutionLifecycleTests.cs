using FlowEngine.Application.Execution;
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

public sealed class ExecutionLifecycleTests
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);
    private static WorkflowDefinition Definition()
    {
        var task = WorkflowTask.Create("a", "A", "test.run", [], new JObject { ["value"] = 1 }, new Dictionary<string, InputBinding>()).Value;
        return WorkflowDefinition.Create("w", "W", 1, [task], new Dictionary<string, WorkflowParameterDefinition>()).Value;
    }

    private sealed class Probe(string stage) : TimeProvider, IHandlerRegistry, ITaskHandler, IAsyncDisposable, IRuntimeInputs
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Calls;
        public int Disposals;
        public int Logs;
        public Action? Preparing;
        public Action? Starting;
        private int _reads;
        private int _clockFailures;

        public override DateTimeOffset GetUtcNow()
        {
            if (Interlocked.Increment(ref _reads) == 2) Starting?.Invoke();
            if (Interlocked.Decrement(ref _clockFailures) >= 0) throw new InvalidOperationException();
            return DateTimeOffset.UnixEpoch;
        }
        public Result<JsonValues> Resolve(WorkflowTask task, JsonValues parameters, ITaskOutputs outputs,
            ExecutionOptions options, int maxErrors, CancellationToken token)
        {
            Preparing?.Invoke();
            return new RuntimeInputs().Resolve(task, parameters, outputs, options, maxErrors, token);
        }

        public async ValueTask<HandlerLease?> ResolveAsync(string type)
        {
            if (stage == "resolution") await Pause();
            return new(this, this);
        }

        private Task Pause()
        {
            Entered.TrySetResult();
            return Release.Task;
        }

        public async Task<TaskExecutionResult> ExecuteAsync(TaskExecutionContext context, CancellationToken token)
        {
            context.Configuration["value"] = 42;
            if (Interlocked.Increment(ref Calls) > 1) return TaskExecutionResult.Success();
            if (stage == "callback")
                token.Register(() => throw new InvalidOperationException());
            if (stage != "disposal") await Pause();
            if (stage == "clock") _clockFailures = 1;
            if (stage == "fault") _clockFailures = 2;
            if (stage == "null") return null!;
            if (stage == "throw") throw new InvalidOperationException();
            if (stage == "failure") return TaskExecutionResult.Fail("expected", "Failure");
            return TaskExecutionResult.Success();
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Increment(ref Disposals) != 1) return;
            if (stage == "disposal") await Pause();
            if (stage is "cleanup" or "failure") throw new InvalidOperationException();
        }

        public ExecutionManager Start()
        {
            var manager = new ExecutionManager(new DagWorkflowPlanner(), new() { MaxConcurrentWorkflows = 1 }, this, this, this,
                (_, _) => { Interlocked.Increment(ref Logs); throw new InvalidOperationException(); });
            manager.Start();
            return manager;
        }
    }

    [Theory]
    [InlineData("resolution", 0)]
    [InlineData("callback", 1)]
    [InlineData("disposal", 1)]
    [InlineData("success", 1)]
    [InlineData("failure", 1)]
    public async Task ConcurrentCancellationOrdersPublication(string stage, int attempts)
    {
        var probe = new Probe(stage);
        var manager = probe.Start();
        try
        {
            var definition = Definition();
            var handle = manager.Submit(definition).Value;
            await probe.Entered.Task.WaitAsync(_timeout);
            var before = handle.Snapshot;
            var requests = Enumerable.Range(0, 16).Select(async _ =>
            {
                await Task.Yield();
                Assert.True(manager.Cancel(before.ExecutionId));
                Assert.Equal(W.Cancelling, handle.Snapshot.Status);
            });
            await Task.WhenAll(requests);
            probe.Release.SetResult();
            var final = await handle.Completion.WaitAsync(_timeout);
            Assert.Equal(stage == "failure" ? W.Failed : W.Cancelled, final.Status);
            Assert.Equal(attempts, final.Tasks["a"].Attempts.Length);
            Assert.Equal(attempts, probe.Calls);
            Assert.Equal(1, probe.Disposals);
            Assert.Equal(stage == "failure" ? T.Failed : attempts == 0 ? T.Cancelled : T.Succeeded, final.Tasks["a"].Status);
            Assert.Equal(1, (int)definition.Tasks[0].Configuration["value"]!);
            Assert.False(manager.Cancel(before.ExecutionId));
            Assert.Same(final, handle.Snapshot);
            Assert.Null(before.CompletedAtUtc);
            Assert.Equal(W.Succeeded, (await manager.Submit(definition).Value.Completion.WaitAsync(_timeout)).Status);
            if (stage == "callback") Assert.True(probe.Logs > 0);
        }
        finally { probe.Release.TrySetResult(); await manager.StopAsync().WaitAsync(_timeout); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancellationBeforeDispatchPreventsResolution(bool atStart)
    {
        var probe = new Probe("prepare");
        var manager = probe.Start();
        try
        {
            void Stop() { _ = manager.StopAsync(); }
            if (atStart) probe.Starting = Stop;
            else probe.Preparing = Stop;
            var handle = manager.Submit(Definition()).Value;
            var final = await handle.Completion.WaitAsync(_timeout);
            Assert.Equal(W.Cancelled, final.Status);
            Assert.Empty(final.Tasks["a"].Attempts);
            Assert.Equal(atStart, final.StartedAtUtc == null);
            Assert.Equal(0, probe.Disposals);
        }
        finally { probe.Release.TrySetResult(); await manager.StopAsync().WaitAsync(_timeout); }
    }

    [Theory]
    [InlineData("clock", "execution_invariant")]
    [InlineData("fault", null)]
    [InlineData("null", "invalid_result")]
    [InlineData("throw", "handler_error")]
    [InlineData("cleanup", "cleanup_error")]
    [InlineData("failure", "expected")]
    public async Task WorkerSurvivesFailuresAndBrokenLogger(string stage, string? code)
    {
        var probe = new Probe(stage);
        var manager = probe.Start();
        try
        {
            var first = manager.Submit(Definition()).Value;
            await probe.Entered.Task.WaitAsync(_timeout);
            var next = manager.Submit(Definition()).Value;
            probe.Release.SetResult();
            if (code == null)
                await Assert.ThrowsAsync<InvalidOperationException>(() => first.Completion.WaitAsync(_timeout));
            else
            {
                var state = await first.Completion.WaitAsync(_timeout);
                Assert.Equal(W.Failed, state.Status);
                Assert.Equal(code, state.Failure!.Code);
                Assert.Equal(TaskAttemptStatus.Failed, state.Tasks["a"].Attempts.Single().Status);
            }
            Assert.Equal(W.Succeeded, (await next.Completion.WaitAsync(_timeout)).Status);
            Assert.False(manager.Cancel(first.Snapshot.ExecutionId));
            Assert.Equal(2, probe.Disposals);
        }
        finally { probe.Release.TrySetResult(); await manager.StopAsync().WaitAsync(_timeout); }
    }

    private sealed class Dependency : IAsyncDisposable
    {
        public bool Disposed;
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
    }
    private sealed class BrokenHandler : ITaskHandler
    {
        public BrokenHandler(Dependency dependency) => throw new InvalidOperationException();
        public Task<TaskExecutionResult> ExecuteAsync(TaskExecutionContext context, CancellationToken token) => throw new NotSupportedException();
    }

    [Fact]
    public async Task ConstructorFailureDisposesDependenciesWithoutAttempt()
    {
        var dependency = new Dependency();
        await using var provider = new ServiceCollection().AddScoped(_ => dependency)
            .AddFlowEngineTasks(t => t.Register<BrokenHandler>("test.run")).BuildServiceProvider(true);
        var manager = new ExecutionManager(new DagWorkflowPlanner(), new(), TimeProvider.System, new RuntimeInputs(),
            provider.GetRequiredService<IHandlerRegistry>(), (_, _) => { });
        manager.Start();
        try
        {
            var state = await manager.Submit(Definition()).Value.Completion.WaitAsync(_timeout);
            Assert.Equal("resolution_error", state.Failure!.Code);
            Assert.Empty(state.Tasks["a"].Attempts);
            Assert.True(dependency.Disposed);
        }
        finally { await manager.StopAsync(); }
    }
}
