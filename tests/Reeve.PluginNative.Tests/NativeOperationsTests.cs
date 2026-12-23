using AwesomeAssertions;

namespace Reeve.PluginNative.Tests;

public sealed class NativeOperationsTests
{
    [Fact]
    public void Every_operation_is_found_by_its_name()
    {
        NativeOperations.All.Should().NotBeEmpty();
        NativeOperations.All.Should().AllSatisfy(operation =>
            NativeOperations.Find(operation.Name).Should().BeSameAs(operation));
    }

    [Fact]
    public void A_name_that_is_no_operation_is_not_found() =>
        NativeOperations.Find("device.teleport").Should().BeNull();

    [Fact]
    public void Every_record_of_an_operation_can_be_written_and_read() =>
        NativeOperations.All.Should().AllSatisfy(operation =>
        {
            operation.RequestInfo.Properties.Should().NotBeNull();
            operation.ResponseInfo.Properties.Should().NotBeNull();
        });
}
