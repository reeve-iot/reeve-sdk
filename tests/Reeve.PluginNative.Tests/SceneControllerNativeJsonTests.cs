using AwesomeAssertions;
using Reeve.Contracts.Devices.Canonical;
using Reeve.PluginAbstractions;

namespace Reeve.PluginNative.Tests;

public sealed class SceneControllerNativeJsonTests
{
    [Fact]
    public void A_remote_without_a_used_dial_leaves_the_member_out_and_reads_back_without_one()
    {
        CanonicalDevice remote = new SceneControllerDevice(Guid.NewGuid(), "1:12", "Remote", Online: true, LastUpdateUtc: null);

        var written = NativeJson.Write(new DeviceStateRequest("1:12") { State = remote });

        written.Should().NotContain("lastUsedDial");
        NativeJson.Read<DeviceStateRequest>(written).State.Should().BeOfType<SceneControllerDevice>()
            .Which.LastUsedDial.Should().BeNull();
    }
}
