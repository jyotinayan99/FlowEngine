using FlowEngine.Application.Execution;
using FlowEngine.Domain.Execution;
using FlowEngine.Domain.Validation;

namespace FlowEngine.UnitTests;

public class FailureTests
{
    [Theory]
    [InlineData("queue_full", FailureCategory.Admission, FailureRecoverability.Transient)]
    [InlineData("artifact_quota_exceeded", FailureCategory.ResourceLimit, FailureRecoverability.RequiresIntervention)]
    [InlineData("artifact_commit_failed", FailureCategory.Infrastructure, FailureRecoverability.Unknown)]
    [InlineData("QUEUE_FULL", FailureCategory.Unknown, FailureRecoverability.Unknown)]
    public void Catalogue(string code, FailureCategory category, FailureRecoverability recoverability)
    {
        Assert.Equal((category, recoverability), FailureCatalogue.Lookup(code));
        var failure = new ExecutionFailure(code, "Safe", FailureStage.HandlerExecution);
        Assert.Equal(category, failure.Category);
        Assert.Equal(FailureStage.HandlerExecution, failure.Stage);
        Assert.Equal(FailureCategory.HandlerExecution, TaskExecutionResult.Fail(code, "Safe").Failure!.Category);
    }

    [Fact]
    public void InvalidClassification()
    {
        foreach (var category in new[] { FailureCategory.Dependency, FailureCategory.Admission, FailureCategory.EngineInvariant, (FailureCategory)99 })
            Assert.Throws<ArgumentException>(() => TaskExecutionResult.Fail("a", "b", category, FailureRecoverability.Unknown));
        Assert.Throws<ArgumentException>(() => TaskExecutionResult.Fail("a", "b", FailureCategory.Unknown, (FailureRecoverability)99));
        Assert.Equal("invalid_result", TaskExecutionResult.Fail(" ", "safe").Failure!.Code);
    }

    [Fact]
    public void BoundsAndImmutability()
    {
        List<ValidationError> errors = [new("x", "x", "")];
        var first = Result<int>.Failure(errors, 1, FailureStage.Submission);
        errors.Add(new("y", "y", ""));
        Assert.False(first.ErrorsTruncated);
        Assert.Single(first.Diagnostic!.Errors);
        Assert.True(Result<int>.Failure(errors, 1, FailureStage.Submission).ErrorsTruncated);
        var next = first.Diagnostic.WithRelated(new("a", "a"), 2).WithRelated(new("b", "b"), 2);
        var last = next.WithRelated(next, 2);
        Assert.False(next.RelatedFailuresTruncated);
        Assert.True(last.RelatedFailuresTruncated);
        Assert.Equal(["a", "b"], last.RelatedFailures.Select(f => f.Code));
    }
}
