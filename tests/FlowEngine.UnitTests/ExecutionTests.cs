using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Workflows;
using Newtonsoft.Json.Linq;
using T = FlowEngine.Domain.Execution.TaskExecutionStatus;
using W = FlowEngine.Domain.Execution.WorkflowExecutionStatus;

namespace FlowEngine.UnitTests;

public class ExecutionTests
{
    [Fact]
    public void AllTerminalStatesRejectFurtherTransitions()
    {
        var now = DateTimeOffset.UnixEpoch;
        var error = new ExecutionFailure("failed", "Failed");
        var pending = new TaskExecution(Guid.CreateVersion7(), Guid.CreateVersion7(), "a", "test.run", now, T.Pending, []);
        var ready = pending.Move(T.Ready, now);
        var running = ready.Move(T.Running, now);
        Assert.Throws<InvalidOperationException>(() => running.Move(T.Succeeded, now.AddTicks(-1)));
        Assert.Throws<InvalidOperationException>(() => ready.Move(T.Failed, now));
        foreach (var terminal in new[]{pending.Move(T.Blocked,now,error),pending.Move(T.Cancelled,now),
            ready.Move(T.Failed,now,error),ready.Move(T.Cancelled,now),running.Move(T.Failed,now,error),
            running.Move(T.Cancelled,now),running.Move(T.Succeeded,now)})
        {
            foreach (var next in Enum.GetValues<T>())
                Assert.Throws<InvalidOperationException>(() => terminal.Move(next, now, next is T.Blocked or T.Failed ? error : null));
            foreach (var attempt in terminal.Attempts)
                foreach (var next in Enum.GetValues<TaskAttemptStatus>())
                    Assert.Throws<InvalidOperationException>(() => attempt.Finish(next, now, next == TaskAttemptStatus.Failed ? error : null));
        }
        var workflow = new WorkflowExecution(Guid.CreateVersion7(), "w", 1, now, W.Pending, System.Collections.Immutable.ImmutableDictionary<string, TaskExecution>.Empty);
        var active = workflow.Move(W.Running, now);
        var stopping = active.Move(W.Cancelling, now);
        foreach (var terminal in new[]{workflow.Move(W.Cancelled,now),active.Move(W.Succeeded,now),
            active.Move(W.Failed,now,error),stopping.Move(W.Failed,now,error),stopping.Move(W.Cancelled,now)})
            foreach (var next in Enum.GetValues<W>())
                Assert.Throws<InvalidOperationException>(() => terminal.Move(next, now, next == W.Failed ? error : null));
    }

    [Fact]
    public void TransitionsPreserveSnapshots()
    {
        var now = TimeProvider.System.GetUtcNow();
        var task = WorkflowTask.Create("a", "A", "test.run", [], new JObject(), new Dictionary<string, InputBinding>()).Value;
        var definition = WorkflowDefinition.Create("w", "W", 1, [task], new Dictionary<string, WorkflowParameterDefinition>()).Value;
        var run = WorkflowExecution.Create(definition, now);
        Assert.NotEqual(run.ExecutionId, WorkflowExecution.Create(definition, now).ExecutionId);
        Assert.Throws<InvalidOperationException>(() => run.Move(W.Succeeded, now));
        var pending = run.Tasks["a"];
        Assert.Throws<InvalidOperationException>(() => pending.Move(T.Running, now));
        var running = pending.Move(T.Ready, now).Move(T.Running, now);
        var done = running.Move(T.Succeeded, now.AddSeconds(1));
        var attempt = Assert.Single(done.Attempts);
        Assert.Equal(1, attempt.AttemptNumber);
        Assert.Equal(7, attempt.AttemptId.Version);
        Assert.Equal(done.CompletedAtUtc, attempt.CompletedAtUtc);
        Assert.Empty(pending.Attempts);
        Assert.Throws<InvalidOperationException>(() => done.Move(T.Cancelled, now.AddSeconds(2)));
        Assert.Throws<InvalidOperationException>(() => attempt.Finish(TaskAttemptStatus.Cancelled, now.AddSeconds(2), null));
        var active = run.Move(W.Running, now);
        Assert.Throws<InvalidOperationException>(() => active.Move(W.Succeeded, now));
        Assert.Throws<InvalidOperationException>(() => pending.Move(T.Ready, now.ToOffset(TimeSpan.FromHours(1))));
        Assert.Throws<InvalidOperationException>(() => (running with { TaskExecutionId = Guid.CreateVersion7() }).Move(T.Succeeded, now));
        Assert.Throws<InvalidOperationException>(() => (attempt with { AttemptNumber = 2 }).Finish(TaskAttemptStatus.Succeeded, now, null));
        Assert.Throws<InvalidOperationException>(() => (pending with { TaskExecutionId = Guid.Empty }).Move(T.Ready, now));
        var finished = active with { Tasks = active.Tasks.SetItem("a", done) };
        Assert.Throws<InvalidOperationException>(() => finished.Move(W.Succeeded, now));
        var wrong = finished with { ExecutionId = Guid.CreateVersion7() };
        Assert.Throws<InvalidOperationException>(() => wrong.Move(W.Succeeded, now.AddSeconds(1)));
        var cancelled = finished.Move(W.Cancelling, now.AddSeconds(1)).Move(W.Cancelled, now.AddSeconds(1));
        Assert.Throws<InvalidOperationException>(() => cancelled.Move(W.Running, now));
    }
}
