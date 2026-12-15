using AwesomeAssertions;
using Reeve.Adapters.Protocol;
using Xunit;

namespace Reeve.Adapters.Protocol.Tests;

public class ProtocolTests
{
    [Fact]
    public void AdapterTopics_Health_ReturnsCorrectTopic()
    {
        var topic = AdapterTopics.Health("echo", "123");
        topic.Should().Be("reeve/adapters/echo/123/health");
    }

    [Fact]
    public void IsCompatible_ReturnsTrueForSameVersion()
    {
        ProtocolConstants.IsCompatible("1").Should().BeTrue();
    }
}
