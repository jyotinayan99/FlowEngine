using FlowEngine.Application.Execution;
using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Workflows;
using FlowEngine.Engine.Execution;
using FlowEngine.Engine.Planning;
using Newtonsoft.Json.Linq;
using T = FlowEngine.Domain.Execution.TaskExecutionStatus;
using W = FlowEngine.Domain.Execution.WorkflowExecutionStatus;

namespace FlowEngine.IntegrationTests;

public sealed partial class RuntimeTests : IHandlerRegistry, ITaskHandler, IAsyncDisposable
{
    private Func<TaskExecutionContext, CancellationToken, Task<TaskExecutionResult>> _execute =
        (c, _) => Task.FromResult(TaskExecutionResult.Success(c.Inputs.Read()));
    private ExecutionManager _manager = null!;
    private Action? _cleanup;
    public ValueTask<HandlerLease?> ResolveAsync(string type) => ValueTask.FromResult<HandlerLease?>(new(this, new Scope(this)));
    private sealed class Scope(RuntimeTests owner) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            owner._cleanup?.Invoke();
            return default;
        }
    }
    public Task<TaskExecutionResult> ExecuteAsync(TaskExecutionContext context, CancellationToken token) => _execute(context, token);
    private void Start(ExecutionOptions? options = null, IArtifactStore? store = null, TimeProvider? clock = null,
        ArtifactOptions? retention = null, Action<Guid, string>? report = null)
    {
        _cleanup = null;
        _manager = new(new DagWorkflowPlanner(), options ?? new(), clock ?? TimeProvider.System, new RuntimeInputs(), this,
            report ?? ((_, _) => { }), store: store, artifactOptions: retention);
        _manager.Start();
    }
    public async ValueTask DisposeAsync()
    {
        if (_manager != null) await _manager.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));
        _root?.Delete(true);
    }
    private static InputBinding From(string task, string key = "x") => TaskOutputBinding.Create(task, key).Value;
    private static InputBinding Param(string key = "x") => ParameterBinding.Create(key).Value;
    private static InputBinding Lit(JToken value) => LiteralBinding.Create(value).Value;
    private static WorkflowTask Node(string id, InputBinding? x = null, InputBinding? y = null, bool always = false)
    {
        Dictionary<string, InputBinding> inputs = [];
        if (x != null) inputs.Add("x", x);
        if (y != null) inputs.Add("y", y);
        return WorkflowTask.Create(id, id, "test.run", [], new JObject(), inputs,
            always ? TriggerRule.AllCompleted : TriggerRule.AllSucceeded).Value;
    }
    private static WorkflowDefinition Flow(params WorkflowTask[] tasks) => WorkflowDefinition.Create("w", "W", 1, [.. tasks],
        new Dictionary<string, WorkflowParameterDefinition>
        {
            ["x"] = WorkflowParameterDefinition.Create(WorkflowParameterType.Integer, value: 3).Value,
            ["y"] = WorkflowParameterDefinition.Create(WorkflowParameterType.Array).Value
        }).Value;
    private static JsonValues Values(JToken x) => new(new Dictionary<string, JToken> { ["x"] = x });
    private Task<WorkflowExecution> Run(WorkflowDefinition flow, JsonValues? parameters = null) =>
        _manager.Submit(new WorkflowExecutionRequest(flow, parameters ?? JsonValues.Empty)).Value.Completion.WaitAsync(TimeSpan.FromSeconds(10));

    [Fact]
    public async Task InlineChain()
    {
        Start();
        _execute = (c, _) =>
        {
            var values = c.Inputs.Read();
            return Task.FromResult(TaskExecutionResult.Success(c.TaskId == "b"
                ? new Dictionary<string, JToken> { ["x"] = (int)values["x"] + (int)values["y"] } : values));
        };
        var flow = Flow(Node("a", Param()), Node("b", From("a"), Param()), Node("c", From("b"), From("a")));
        var value = new JValue(8);
        var submitted = Run(flow, Values(value));
        value.Value = 7;
        var defaults = await Run(flow);
        Assert.Equal(6, (int)defaults.Tasks["c"].Outputs!.Read()["x"]);
        var final = await submitted;
        Assert.Equal(W.Succeeded, final.Status);
        Assert.Equal(16, (int)final.Tasks["c"].Outputs!.Read()["x"]);
        Assert.Equal(8, (int)final.Tasks["c"].Outputs!.Read()["y"]);
    }

    [Fact]
    public async Task MissingAndUnavailable()
    {
        Start();
        var result = await Run(Flow(Node("a", Param("y")), Node("b", From("a")), Node("c", From("a"), always: true),
            Node("d"), Node("e", From("d"), From("d", "other")), Node("f", Lit(false))));
        Assert.Equal(W.Failed, result.Status);
        Assert.Equal(T.Blocked, result.Tasks["b"].Status);
        Assert.Equal("parameter_value_missing", result.Tasks["a"].Failure!.Code);
        Assert.Equal("task_output_unavailable", result.Tasks["c"].Failure!.Code);
        Assert.Empty(result.Tasks["c"].Attempts);
        Assert.Empty(result.Tasks["d"].Outputs!.Read());
        Assert.Equal("task_output_missing", result.Tasks["e"].Failure!.Code);
        Assert.Equal(2, result.Tasks["e"].Failure!.Errors.Length);
        Assert.False((bool)result.Tasks["f"].Outputs!.Read()["x"]);
    }

    [Fact]
    public async Task NullAndEmptySurviveFanOut()
    {
        Start();
        var result = await Run(Flow(Node("a", Lit(JValue.CreateNull()), Lit("")), Node("b", Lit(new JArray()), Lit(new JObject())),
            Node("c", From("a"), From("b")), Node("d", From("b"), From("a", "y")), Node("e", From("b", "y"), Lit(0))));
        var c = result.Tasks["c"].Outputs!.Read();
        Assert.Equal(JTokenType.Null, c["x"].Type);
        ((JArray)c["y"]).Add(1);
        Assert.Empty(result.Tasks["d"].Outputs!.Read()["x"]);
        Assert.Empty(result.Tasks["b"].Outputs!.Read()["x"]);
        Assert.Equal("", (string?)result.Tasks["d"].Outputs!.Read()["y"]);
        Assert.Equal(JTokenType.Object, result.Tasks["e"].Outputs!.Read()["x"].Type);
        Assert.Equal(0, (int)result.Tasks["e"].Outputs!.Read()["y"]);
    }

    [Theory]
    [InlineData(6, 7, 14, "task_input_limit_exceeded", 0)]
    [InlineData(7, 6, 14, "task_output_limit_exceeded", 1)]
    [InlineData(7, 7, 13, "execution_output_limit_exceeded", 1)]
    [InlineData(7, 7, 14, null, 1)]
    public async Task Budgets(int input, int output, int total, string? error, int attempts)
    {
        Start(new() { MaxTaskInputBytes = input, MaxTaskOutputBytes = output, MaxExecutionOutputBytes = total });
        var result = await Run(Flow(Node("a", Lit(0)), Node("b", Lit(1))));
        Assert.Equal(error, result.Tasks["b"].Failure?.Code);
        Assert.Equal(attempts, result.Tasks["b"].Attempts.Length);
        Assert.Equal(error == null, result.Tasks["b"].Outputs != null);
        Assert.Equal(W.Succeeded, (await Run(Flow(Node("a")))).Status);
    }

    [Fact]
    public async Task OutputCountAndDefaultBudget()
    {
        Start(new() { MaxOutputsPerTask = 1, MaxRuntimeParameterBytes = 7 });
        var flow = Flow(Node("a", Lit(0), Lit(0)));
        Assert.Equal("runtime_parameter_limit_exceeded", _manager.Submit(new WorkflowExecutionRequest(flow, Values(10))).Errors.Single().Code);
        Assert.Equal("task_output_limit_exceeded", (await Run(flow)).Failure!.Code);
    }

    [Fact]
    public async Task SubmissionRejectionDoesNotOccupyQueue()
    {
        Start(new() { MaxConcurrentWorkflows = 1, MaxQueuedWorkflows = 1 });
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _execute = async (_, token) =>
        {
            entered.TrySetResult();
            await release.Task.WaitAsync(token);
            return TaskExecutionResult.Success();
        };
        var flow = Flow(Node("a", Param()));
        var running = Run(flow);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var invalid = new WorkflowExecutionRequest(flow, Values("1"));
        Assert.Equal("parameter_type_mismatch", _manager.Submit(invalid).Errors.Single().Code);
        var queued = _manager.Submit(flow).Value;
        Assert.Equal("parameter_type_mismatch", _manager.Submit(invalid).Errors.Single().Code);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => _manager.Submit(flow, cancelled.Token));
        release.SetResult();
        Assert.Equal(W.Succeeded, (await running).Status);
        Assert.Equal(W.Succeeded, (await queued.Completion.WaitAsync(TimeSpan.FromSeconds(5))).Status);
    }

    [Fact]
    public async Task BindingOrderAndAggregateCap()
    {
        _manager = new(new DagWorkflowPlanner(), new(), TimeProvider.System, new RuntimeInputs(), this,
            (_, _) => { }, new() { MaxValidationErrors = 1 });
        _manager.Start();
        var flow = Flow(Node("a"), Node("b", From("a"), Param("y")));
        var failure = (await Run(flow)).Tasks["b"].Failure!;
        Assert.True(failure.ErrorsTruncated);
        Assert.Equal("task_output_missing", failure.Code);
        Assert.Equal("/tasks/b/inputs/x", Assert.Single(failure.Errors).Path);
    }

    [Fact]
    public async Task NestedObjectsAndExternalReferencesRemainOrdinaryData()
    {
        Start();
        var data = new JObject { ["kind"] = "external", ["nested"] = new JObject { ["kind"] = "flowengine.artifact" } };
        var result = await Run(Flow(Node("a", Lit(data)), Node("b", From("a"), From("a"))));
        Assert.Equal(W.Succeeded, result.Status);
        Assert.True(JToken.DeepEquals(data, result.Tasks["b"].Outputs!.Read()["y"]));
    }

    [Theory]
    [InlineData("invalid-name")]
    [InlineData("unsupported-token")]
    [InlineData("depth")]
    public async Task InvalidOutputsAreWithheld(string mode)
    {
        Start(new() { MaxRuntimeJsonDepth = 2 });
        _execute = (_, _) => Task.FromResult(TaskExecutionResult.Success(new Dictionary<string, JToken>
        {
            ["ok"] = true,
            [mode == "invalid-name" ? "invalid name" : "x"] = mode == "depth"
                ? new JArray { new JObject() } : mode == "unsupported-token" ? new JValue(Guid.NewGuid()) : new JValue(0)
        }));
        var result = await Run(Flow(Node("a")));
        Assert.Equal("task_output_limit_exceeded", result.Failure!.Code);
        Assert.Null(result.Tasks["a"].Outputs);
        Assert.Equal(TaskAttemptStatus.Failed, Assert.Single(result.Tasks["a"].Attempts).Status);
    }
}
