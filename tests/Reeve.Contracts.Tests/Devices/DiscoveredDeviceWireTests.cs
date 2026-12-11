using System.Text.Json;
using AwesomeAssertions;
using Reeve.Contracts.Devices.Canonical;
using Reeve.Contracts.Devices.Canonical.Generated;
using Reeve.PluginAbstractions;

namespace Reeve.Contracts.Tests.Devices;

public sealed class DiscoveredDeviceWireTests
{
    [Fact]
    public void A_discovered_chime_crosses_the_wire_as_a_chime_with_its_play_verb_sounds_and_switch()
    {
        TypedDiscoveredDevice chime = new DiscoveredChimeDevice("77:5", "Front door", null,
            Command: new DiscoveredEnumFeature("play_chime_sound", "Play", true, ChimeCommandTokens.All),
            Sound: new DiscoveredEnumFeature("chime_sound", "Sound", true, ["Ding Dong", "Westminster"]),
            Enabled: new DiscoveredToggleFeature("chime_enabled", "Enabled", true));

        var json = JsonSerializer.Serialize(chime, JsonSerializerOptions.Web);
        var read = JsonSerializer.Deserialize<TypedDiscoveredDevice>(json, JsonSerializerOptions.Web);

        JsonElement.Parse(json).GetProperty("deviceKind").GetString().Should().Be("chime");
        read.Should().BeOfType<DiscoveredChimeDevice>().Which.Should().BeEquivalentTo(chime);
    }

    [Fact]
    public void A_discovered_sensor_keeps_its_rain_and_freeze_features_across_the_wire()
    {
        TypedDiscoveredDevice sensor = new DiscoveredSensorDevice("77:44", "Garden", null)
        {
            RainDetected = new DiscoveredToggleFeature("rain_detected", "Rain Detected", false),
            FreezeDetected = new DiscoveredToggleFeature("freeze_detected", "Freeze Detected", false),
        };

        var json = JsonSerializer.Serialize(sensor, JsonSerializerOptions.Web);
        var read = JsonSerializer.Deserialize<TypedDiscoveredDevice>(json, JsonSerializerOptions.Web);

        read.Should().BeOfType<DiscoveredSensorDevice>().Which.Should().BeEquivalentTo(sensor);
    }

    [Fact]
    public void A_chime_is_a_chime_device_whose_only_command_is_play()
    {
        var chime = new ChimeDevice(Guid.NewGuid(), "77:5", "Front door", Online: true, LastUpdateUtc: null,
            Sound: "Westminster", Enabled: true);

        chime.Type.Should().Be(DeviceType.Chime);
        CanonicalCapabilityCatalog.Chime.Single(d => d.IsCommand).AllowedTokens.Should().Equal(ChimeCommandTokens.All);
    }
}
