using System.Text.Json;
using AwesomeAssertions;
using Reeve.Contracts.Devices.Canonical;
using Reeve.PluginAbstractions;

namespace Reeve.Contracts.Tests.Devices;

public sealed class SceneControllerLastUsedDialTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(null)]
    public void A_scene_controller_keeps_its_last_used_dial_across_the_wire(int? dial)
    {
        var remote = new SceneControllerDevice(Guid.NewGuid(), "1:12", "Remote", Online: true, LastUpdateUtc: null)
        {
            LastUsedDial = dial,
        };

        var read = JsonSerializer.Deserialize<SceneControllerDevice>(
            JsonSerializer.Serialize(remote, JsonSerializerOptions.Web), JsonSerializerOptions.Web);

        read.Should().Be(remote);
    }

    [Fact]
    public void A_state_written_without_the_member_has_no_last_used_dial()
    {
        var read = JsonSerializer.Deserialize<SceneControllerDevice>(
            """{"id":"6f1c2a34-0b5d-4e6f-8a7b-9c0d1e2f3a4b","sourceId":"1:12","friendlyName":"Remote","online":true}""",
            JsonSerializerOptions.Web);

        read!.LastUsedDial.Should().BeNull();
    }

    [Fact]
    public void A_discovered_scene_controller_keeps_the_declared_last_used_dial_across_the_wire()
    {
        TypedDiscoveredDevice discovered = new DiscoveredSceneControllerDevice("1:12", "Remote", null, [])
        {
            LastUsedDial = new DiscoveredNumericFeature("dial", "Last used dial", false, 1, 3, 1),
        };

        var read = JsonSerializer.Deserialize<TypedDiscoveredDevice>(
            JsonSerializer.Serialize(discovered, JsonSerializerOptions.Web), JsonSerializerOptions.Web);

        read.Should().BeOfType<DiscoveredSceneControllerDevice>().Which.Should().BeEquivalentTo(discovered);
    }

    [Fact]
    public void A_description_written_without_the_member_declares_no_last_used_dial()
    {
        var read = JsonSerializer.Deserialize<TypedDiscoveredDevice>(
            """{"deviceKind":"sceneController","sourceId":"1:12","friendlyName":"Remote","availableEventTypes":[]}""",
            JsonSerializerOptions.Web);

        read.Should().BeOfType<DiscoveredSceneControllerDevice>().Which.LastUsedDial.Should().BeNull();
    }
}
