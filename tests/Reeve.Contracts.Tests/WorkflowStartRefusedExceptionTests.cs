using AwesomeAssertions;
using Reeve.PluginAbstractions;

namespace Reeve.Contracts.Tests;

public sealed class WorkflowStartRefusedExceptionTests
{
    private static readonly Guid Workflow = Guid.Parse("0b6f5c55-7a3c-4c2e-9d0a-5d7f2a1e3b40");

    [Theory]
    [InlineData(WorkflowStartRefusalReason.NotRunnable)]
    [InlineData(WorkflowStartRefusalReason.QueueFull)]
    [InlineData(WorkflowStartRefusalReason.NotAdmitted)]
    public void A_refusal_that_is_not_over_a_version_is_built_as_the_base_exception(WorkflowStartRefusalReason reason)
    {
        var refused = new WorkflowStartRefusedException(Workflow, reason, "refused", null);

        refused.Reason.Should().Be(reason);
        refused.WorkflowId.Should().Be(Workflow);
    }

    [Theory]
    [InlineData(WorkflowStartRefusalReason.DoesNotCompile)]
    [InlineData(WorkflowStartRefusalReason.CompilationUnanswered)]
    public void A_refusal_over_a_version_is_refused_by_the_base_exception(WorkflowStartRefusalReason reason)
    {
        var build = () => new WorkflowStartRefusedException(Workflow, reason, "refused", null);

        build.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("reason");
    }

    [Fact]
    public void A_refusal_over_a_version_is_built_as_the_version_exception()
    {
        var version = Guid.Parse("5e2d9a18-3c47-4f6b-8e21-9a0c4d7b6f13");

        var refused = new WorkflowVersionRefusedException(
            Workflow, WorkflowStartRefusalReason.CompilationUnanswered, Workflow, version, [], "unanswered", null);

        refused.Reason.Should().Be(WorkflowStartRefusalReason.CompilationUnanswered);
        refused.RefusedVersionId.Should().Be(version);
    }

    [Fact]
    public void A_refusal_that_is_not_over_a_version_is_refused_by_the_version_exception()
    {
        var build = () => new WorkflowVersionRefusedException(
            Workflow, WorkflowStartRefusalReason.NotRunnable, Workflow, Guid.NewGuid(), [], "refused", null);

        build.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("reason");
    }
}
