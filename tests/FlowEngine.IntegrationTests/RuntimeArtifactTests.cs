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
    private DirectoryInfo? _root;
    private static readonly ArtifactMetadata _metadata = ArtifactMetadata.Create("application/octet-stream", "../display").Value;
    private FileSystemArtifactStore Storage()
    {
        _root = Directory.CreateTempSubdirectory();
        return new(new() { Root = _root.FullName, TransferBufferBytes = 2, MaxArtifactBytes = 8 });
    }
    private static TaskExecutionResult Output(JToken token) => TaskExecutionResult.Success(new Dictionary<string, JToken> { ["x"] = token });
    private static async Task<ArtifactReference> Write(TaskExecutionContext context, params byte[] data)
    {
        using var source = new NonSeekable(data);
        var reference = (await context.Artifacts.CreateAsync(source, _metadata)).Value;
        Assert.True(source.CanRead);
        Assert.Equal(7, reference.ArtifactId.Version);
        Assert.Equal(context.WorkflowExecutionId, reference.ExecutionId);
        Assert.Equal(context.TaskId, reference.ProducerTaskId);
        Assert.Equal(context.AttemptId, reference.ProducerAttemptId);
        Assert.Equal(data.Length, reference.SizeInBytes);
        Assert.Equal(TimeSpan.Zero, reference.CreatedAt.Offset);
        Assert.Equal("artifact_access_denied", (await context.Artifacts.OpenReadAsync(reference)).Errors.Single().Code);
        return reference;
    }

    private sealed class NonSeekable(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
    }

    [Fact]
    public async Task AuthorizedForwardingAndReaderClosure()
    {
        Start(store: Storage());
        Stream? abandoned = null;
        ITaskArtifacts? previous = null;
        _execute = async (c, _) =>
        {
            if (c.TaskId == "a")
            {
                await Write(c);
                return Output((await Write(c, 1, 2, 3, 4, 5)).ToJson());
            }
            Assert.True(ArtifactReference.TryParse(c.Inputs.Read()["x"], out var id));
            var reference = c.Artifacts.Resolve(id).Value;
            Assert.Equal("a", reference.ProducerTaskId);
            if (c.TaskId == "b")
            {
                previous = c.Artifacts;
                abandoned = (await c.Artifacts.OpenReadAsync(reference)).Value;
                return Output(reference.ToJson());
            }
            Assert.False(abandoned!.CanRead);
            Assert.True((await previous!.OpenReadAsync(reference)).IsFailure);
            await using var stream = (await c.Artifacts.OpenReadAsync(reference)).Value;
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, copy.ToArray());
            return TaskExecutionResult.Success();
        };
        var result = await Run(Flow(Node("a"), Node("b", From("a")), Node("c", From("b"))));
        Assert.Equal(W.Succeeded, result.Status);
        Assert.Single(_root!.GetFiles("*.artifact"));
        Assert.Empty(_root.GetFiles("*.staging"));
    }

    [Theory]
    [InlineData("handler", "failed")]
    [InlineData("scope", "cleanup_error")]
    [InlineData("commit", "artifact_commit_failed")]
    [InlineData("invalid", "artifact_reference_invalid")]
    [InlineData("quota", "artifact_quota_exceeded")]
    public async Task Rollback(string stage, string code)
    {
        Start(store: Storage());
        _execute = async (c, _) =>
        {
            var first = await Write(c, 1);
            var second = await Write(c, 2);
            if (stage == "handler") return TaskExecutionResult.Fail("failed", "Failure");
            if (stage == "scope") _cleanup = () => throw new IOException();
            if (stage == "invalid") return Output(new JObject { ["kind"] = "flowengine.artifact" });
            if (stage == "quota")
            {
                var failed = await c.Artifacts.CreateAsync(new MemoryStream(new byte[9]), _metadata);
                return TaskExecutionResult.Fail(failed.Errors.Single().Code, "Quota");
            }
            var outputs = new Dictionary<string, JToken> { ["x"] = first.ToJson(), ["y"] = second.ToJson() };
            if (stage == "commit")
            {
                // Commit visits UUIDs in ascending order. Fail only the second rename.
                var id = new[] { first.ArtifactId, second.ArtifactId }.Max();
                File.Delete(_root!.GetFiles($"*{id:N}.staging").Single().FullName);
            }
            return TaskExecutionResult.Success(outputs);
        };
        var result = await Run(Flow(Node("a")));
        Assert.Equal(code, result.Failure!.Code);
        Assert.Null(result.Tasks["a"].Outputs);
        Assert.Equal(TaskAttemptStatus.Failed, result.Tasks["a"].Attempts.Single().Status);
        Assert.Empty(_root!.GetFiles("*.artifact"));
        Assert.Empty(_root.GetFiles("*.staging"));
    }

    [Fact]
    public async Task LiteralAndParameterCannotAuthorizeOrForward()
    {
        Start(store: Storage());
        ArtifactReference? created = null;
        _execute = async (c, _) =>
        {
            if (created == null)
            {
                created = await Write(c, 8);
                return Output(created.ToJson());
            }
            Assert.True(c.Artifacts.Resolve(created.ArtifactId).IsFailure);
            Assert.True((await c.Artifacts.OpenReadAsync(created)).IsFailure);
            return Output(c.Inputs.Read()["x"]);
        };
        Assert.Equal(W.Succeeded, (await Run(Flow(Node("a")))).Status);
        var envelope = created!.ToJson();
        var flow = WorkflowDefinition.Create("w", "W", 1, [Node("a", Lit(envelope)), Node("b", Param())],
            new Dictionary<string, WorkflowParameterDefinition> { ["x"] = WorkflowParameterDefinition.Create(WorkflowParameterType.Object).Value }).Value;
        var result = await Run(flow, Values(envelope));
        Assert.All(result.Tasks.Values, t => Assert.Equal("artifact_access_denied", t.Failure!.Code));
        Assert.Single(_root!.GetFiles("*.artifact"));
    }
}
