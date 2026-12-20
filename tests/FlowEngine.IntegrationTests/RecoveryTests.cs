using System.Reflection;
using FlowEngine.Application.Execution;
using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Validation;
using FlowEngine.Engine.Execution;
using T = FlowEngine.Domain.Execution.TaskExecutionStatus;
using W = FlowEngine.Domain.Execution.WorkflowExecutionStatus;

namespace FlowEngine.IntegrationTests;

public sealed partial class RuntimeTests
{
    private sealed class ThrowingStore(IArtifactStore inner) : IArtifactStore
    {
        public bool FailCommit;
        public bool FailDelete;
        public Action? BeforeDelete;
        public Action? BeforeWriteReturns;
        public bool ProviderRollsBack;
        private ArtifactKey? _pending;
        public int Disposals;
        public void Initialize() => inner.Initialize();
        public async Task<Result<long>> StageAsync(ArtifactKey key, Stream content, CancellationToken token)
        {
            var result = await inner.StageAsync(key, content, token);
            if (result.IsSuccess && BeforeWriteReturns != null)
            {
                TaskCompletionSource cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
                using var registration = token.Register(() => cancelled.TrySetResult());
                BeforeWriteReturns();
                await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }
            if (ProviderRollsBack && token.IsCancellationRequested)
            {
                // Model the provider's failed removal before cancellation leaves StageAsync.
                try { Delete(key); }
                catch (IOException) { _pending = key; }
            }
            token.ThrowIfCancellationRequested();
            return result;
        }
        public Result<Stream> OpenRead(ArtifactKey key) => inner.OpenRead(key);
        public Result<bool> Commit(ArtifactKey key) => FailCommit ? throw new IOException("sensitive") : inner.Commit(key);
        public Result<bool> Delete(ArtifactKey key)
        {
            BeforeDelete?.Invoke();
            if (FailDelete) throw new IOException("sensitive");
            if (_pending == key) _pending = null;
            return inner.Delete(key);
        }
        public IReadOnlyList<ArtifactKey> PendingDeletion() => _pending is { } key ? [key] : inner.PendingDeletion();
        public void Dispose()
        {
            Interlocked.Increment(ref Disposals);
            inner.Dispose();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProviderFaultsRespectPublication(bool fail)
    {
        var store = new ThrowingStore(Storage()) { FailCommit = fail, FailDelete = true };
        var diagnostics = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Start(new() { MaxConcurrentWorkflows = 1, MaxRelatedFailures = 1 }, store, report: (_, text) => diagnostics.Enqueue(text));
        _execute = async (c, _) =>
        {
            await Write(c, 1);
            return Output((await Write(c, 2)).ToJson());
        };
        var final = await Run(Flow(Node("a")));
        Assert.Equal(fail ? W.Failed : W.Succeeded, final.Status);
        if (fail)
        {
            Assert.Equal("artifact_commit_failed", final.Failure!.Code);
            Assert.Equal(FailureStage.OutputPublication, final.Failure.Stage);
            Assert.True(final.Failure.RelatedFailuresTruncated);
            Assert.Equal("artifact_cleanup_failed", Assert.Single(final.Failure.RelatedFailures).Code);
            Assert.Null(final.Tasks["a"].Outputs);
        }
        else
        {
            Assert.Null(final.Failure);
            Assert.Equal(T.Succeeded, final.Tasks["a"].Status);
            Assert.NotNull(final.Tasks["a"].Outputs);
        }
        Assert.NotEmpty(diagnostics);
        Assert.DoesNotContain(diagnostics, d => d.Contains("sensitive"));
        store.FailDelete = store.FailCommit = false;
        _manager.Retention!.Sweep();
        Assert.Empty(_root!.GetFiles("*.staging"));
        Assert.Equal(fail ? 0 : 1, _root.GetFiles("*.artifact").Length);
        Assert.Equal(fail ? W.Failed : W.Succeeded, final.Status);
        Assert.Equal(W.Succeeded, (await Run(Flow(Node("a")))).Status);
    }

    [Fact]
    public async Task RegistryLossStopsAdmissionAndDrainsOtherWorkers()
    {
        var store = new ThrowingStore(Storage());
        Start(new() { MaxConcurrentWorkflows = 2 }, store);
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource finish = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource secondEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var timeout = TimeSpan.FromSeconds(10);
        _execute = async (c, token) =>
        {
            if (c.TaskId == "hold")
            {
                await Write(c, 1);
                using var registration = token.Register(() => cancelled.TrySetResult());
                entered.SetResult();
                await finish.Task.WaitAsync(timeout);
                return TaskExecutionResult.Fail("late", "Late failure");
            }
            secondEntered.SetResult();
            await release.Task.WaitAsync(timeout);
            return TaskExecutionResult.Success();
        };
        var active = _manager.Submit(Flow(Node("hold"))).Value;
        try
        {
            await entered.Task.WaitAsync(timeout);
            var broken = _manager.Submit(Flow(Node("break"))).Value;
            var queued = _manager.Submit(Flow(Node("queued"))).Value;
            // Both workers are paused before publication. Remove just the second registration.
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var gate = (Lock)typeof(ExecutionManager).GetField("_gate", flags)!.GetValue(_manager)!;
            var registry = (Dictionary<Guid, Coordinator>)typeof(ExecutionManager).GetField("_active", flags)!.GetValue(_manager)!;
            await secondEntered.Task.WaitAsync(timeout);
            lock (gate) Assert.True(registry.Remove(broken.Snapshot.ExecutionId));
            release.SetResult();
            await cancelled.Task.WaitAsync(timeout);
            var failure = _manager.FatalFailure;
            Assert.Equal(FailureCategory.EngineInvariant, failure!.Category);
            Assert.Equal(W.Cancelled, (await queued.Completion.WaitAsync(timeout)).Status);
            await Assert.ThrowsAsync<InvalidOperationException>(() => broken.Completion.WaitAsync(timeout));
            var rejected = _manager.Submit(Flow(Node("a")));
            Assert.Equal("unavailable", rejected.Errors.Single().Code);
            Assert.Equal(FailureStage.Admission, rejected.Diagnostic!.Stage);
            var stop = _manager.StopAsync();
            Assert.False(stop.IsCompleted);
            Assert.Equal(0, store.Disposals);
            finish.SetResult();
            await Task.WhenAll(stop, _manager.StopAsync()).WaitAsync(timeout);
            Assert.Equal(1, store.Disposals);
            Assert.Same(failure, _manager.FatalFailure);
            Assert.Equal(W.Failed, (await active.Completion).Status);
        }
        finally { release.TrySetResult(); finish.TrySetResult(); }
    }

    private sealed class FaultClock : TimeProvider
    {
        public bool Fail;
        public override DateTimeOffset GetUtcNow()
        {
            if (!Fail) return DateTimeOffset.UnixEpoch;
            Fail = false;
            throw new InvalidOperationException("sensitive");
        }
    }

    [Fact]
    public async Task InvariantOverridesOrdinaryFailureAndWorkerRecovers()
    {
        var clock = new FaultClock();
        Start(new() { MaxConcurrentWorkflows = 1 }, clock: clock);
        _execute = (c, _) =>
        {
            clock.Fail = c.TaskId == "c";
            return Task.FromResult(c.TaskId == "b" ? TaskExecutionResult.Fail("ordinary", "Failed") : Output(1));
        };
        var failed = await Run(Flow(Node("a"), Node("b"), Node("c"), Node("d")));
        Assert.Equal("execution_invariant", failed.Failure!.Code);
        Assert.Equal(FailureStage.OutputPublication, failed.Failure.Stage);
        Assert.Equal(FailureCategory.EngineInvariant, failed.Failure.Category);
        Assert.DoesNotContain("sensitive", failed.Failure.Message);
        Assert.Equal("ordinary", Assert.Single(failed.Failure.RelatedFailures).Code);
        Assert.Equal("ordinary", failed.Tasks["b"].Failure!.Code);
        Assert.Equal(1, (int)failed.Tasks["a"].Outputs!.Read()["x"]);
        Assert.Equal(TaskAttemptStatus.Failed, Assert.Single(failed.Tasks["c"].Attempts).Status);
        Assert.Equal(T.Cancelled, failed.Tasks["d"].Status);
        Assert.Equal(W.Succeeded, (await Run(Flow(Node("a")))).Status);
    }

    [Fact]
    public async Task DeepBlockingAndFanOut()
    {
        Start();
        var nodes = Enumerable.Range(1, 1000).Select(i => Node("a" + i, From("a" + (i - 1))));
        var leaves = Enumerable.Range(1, 1000).Select(i => Node("b" + i, From("a0")));
        var final = await Run(Flow([Node("a0", Param("y")), .. nodes, .. leaves]));
        Assert.Equal(2000, final.Summary.Blocked);
        Assert.Equal(1, final.Summary.Failed);
        Assert.Equal("a999", Assert.Single(final.Tasks["a1000"].Failure!.Dependencies).TaskId);
    }

    [Fact]
    public async Task CancellationDoesNotHideScopeFailure()
    {
        Start();
        _cleanup = () => throw new IOException("private");
        _execute = (c, token) =>
        {
            _manager.Cancel(c.WorkflowExecutionId);
            token.ThrowIfCancellationRequested();
            return Task.FromResult(TaskExecutionResult.Success());
        };
        var result = await Run(Flow(Node("a")));
        Assert.Equal(W.Failed, result.Status);
        Assert.Equal(FailureStage.HandlerCleanup, result.Failure!.Stage);
        Assert.Equal("cleanup_error", result.Failure.Code);
        Assert.DoesNotContain("private", result.Failure.Message);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false, true)]
    public async Task CancellationWaitsForRollback(bool failDelete, bool cancelWrite, bool earlierFailure, bool providerRollback = false)
    {
        _root = Directory.CreateTempSubdirectory();
        var storage = new FlowEngine.Infrastructure.FileSystemArtifactStore(new()
        {
            Root = _root.FullName,
            MaxTotalArtifactBytes = 1
        });
        var store = new ThrowingStore(storage) { FailDelete = failDelete, ProviderRollsBack = providerRollback };
        Start(new() { MaxConcurrentWorkflows = 1 }, store);
        TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource proceed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _execute = async (c, token) =>
        {
            ready.SetResult();
            await proceed.Task.WaitAsync(token);
            if (cancelWrite) store.BeforeWriteReturns = () => _manager.Cancel(c.WorkflowExecutionId);
            using var source = new MemoryStream([42]);
            var written = await c.Artifacts.CreateAsync(source, _metadata, token);
            Assert.True(written.IsSuccess);
            _manager.Cancel(c.WorkflowExecutionId);
            if (earlierFailure) return TaskExecutionResult.Fail("original", "Handler failed.");
            token.ThrowIfCancellationRequested();
            return Output(written.Value.ToJson());
        };

        var handle = _manager.Submit(Flow(Node("a"))).Value;
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
        T? duringDelete = null;
        var deletes = 0;
        store.BeforeDelete = () =>
        {
            deletes++;
            duringDelete = handle.Snapshot.Tasks["a"].Status;
        };
        proceed.SetResult();
        var final = await handle.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        var task = final.Tasks["a"];
        Assert.Equal(T.Running, duringDelete);
        Assert.Equal(1, deletes);
        Assert.Null(task.Outputs);
        Assert.Empty(_root.GetFiles("*.artifact"));
        Assert.Equal(failDelete ? W.Failed : W.Cancelled, final.Status);
        Assert.Equal(failDelete ? T.Failed : T.Cancelled, task.Status);
        Assert.Equal(failDelete ? TaskAttemptStatus.Failed : TaskAttemptStatus.Cancelled, Assert.Single(task.Attempts).Status);
        if (!failDelete)
        {
            Assert.Null(task.Failure);
            Assert.Empty(_root.GetFiles("*.staging"));
            return;
        }

        Assert.Equal(earlierFailure ? "original" : "artifact_cleanup_failed", task.Failure!.Code);
        Assert.Equal(task.Failure.Code, final.Failure!.Code);
        if (earlierFailure) Assert.Equal("artifact_cleanup_failed", Assert.Single(task.Failure.RelatedFailures).Code);
        else
        {
            Assert.Equal(FailureCategory.Cleanup, task.Failure.Category);
            Assert.Equal(cancelWrite ? FailureStage.HandlerExecution : FailureStage.HandlerCleanup, task.Failure.Stage);
        }

        Assert.Single(_root.GetFiles("*.staging"));
        store.BeforeDelete = store.BeforeWriteReturns = null;
        store.FailDelete = false;
        var key = new ArtifactKey(Guid.CreateVersion7(), Guid.CreateVersion7());
        using var probe = new MemoryStream([1]);
        var rejected = await storage.StageAsync(key, probe, default);
        Assert.Equal("artifact_quota_exceeded", Assert.Single(rejected.Errors).Code);
        _manager.Retention!.Sweep();
        Assert.Empty(_root.GetFiles("*.staging"));
        probe.Position = 0;
        Assert.True((await storage.StageAsync(key, probe, default)).IsSuccess);
        Assert.True(storage.Delete(key).IsSuccess);
        Assert.Same(final, handle.Snapshot);
    }
}
