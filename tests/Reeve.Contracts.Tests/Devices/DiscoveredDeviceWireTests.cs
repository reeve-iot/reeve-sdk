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

    [Fact]
    public void A_discovered_appliance_crosses_the_wire_as_an_appliance_with_its_programme_state_and_verbs()
    {
        TypedDiscoveredDevice appliance = new DiscoveredApplianceDevice("1:1", "Dishwasher", null,
            DeviceClass: new DiscoveredEnumFeature("device_type", "Appliance", false, [ApplianceDeviceClassTokens.Dishwasher]),
            OperationalState: new DiscoveredEnumFeature("operational_state", "State", false, ApplianceOperationalStateTokens.All),
            Command: new DiscoveredEnumFeature("operational_command", "Command", true,
                [ApplianceCommandTokens.Start, ApplianceCommandTokens.Stop]),
            Mode: new DiscoveredEnumFeature("dishwasher_mode", "Mode", true, ["Normal", "Eco", "Intensive"]),
            Phase: new DiscoveredTextFeature("current_phase", "Phase", false),
            RemainingTime: new DiscoveredNumericFeature("countdown_time", "Remaining", false, 0, 259200, 1, CanonicalUnits.Second),
            Error: new DiscoveredTextFeature("operational_error", "Error", false),
            IsOn: new DiscoveredToggleFeature("on_off", "Power", true));

        var json = JsonSerializer.Serialize(appliance, JsonSerializerOptions.Web);
        var read = JsonSerializer.Deserialize<TypedDiscoveredDevice>(json, JsonSerializerOptions.Web);

        JsonElement.Parse(json).GetProperty("deviceKind").GetString().Should().Be("appliance");
        read.Should().BeOfType<DiscoveredApplianceDevice>().Which.Should().BeEquivalentTo(appliance);
    }

    [Fact]
    public void A_discovered_sensor_keeps_its_energy_price_and_currency_across_the_wire()
    {
        TypedDiscoveredDevice tariff = new DiscoveredSensorDevice("1:2", "Electricity tariff", null)
        {
            EnergyPrice = new DiscoveredNumericFeature("current_price", "Price", false),
            EnergyPriceCurrency = new DiscoveredTextFeature("currency", "Currency", false),
        };

        var json = JsonSerializer.Serialize(tariff, JsonSerializerOptions.Web);
        var read = JsonSerializer.Deserialize<TypedDiscoveredDevice>(json, JsonSerializerOptions.Web);

        read.Should().BeOfType<DiscoveredSensorDevice>().Which.Should().BeEquivalentTo(tariff);
    }

    [Fact]
    public void An_appliance_is_an_appliance_device_whose_only_command_is_its_programme_verbs()
    {
        var washer = new ApplianceDevice(Guid.NewGuid(), "1:3", "Washer", Online: true, LastUpdateUtc: null,
            DeviceClass: ApplianceDeviceClassTokens.LaundryWasher, OperationalState: ApplianceOperationalStateTokens.Running,
            Phase: "Rinse", RemainingTime: 1800);

        washer.Type.Should().Be(DeviceType.Appliance);
        CanonicalCapabilityCatalog.Appliance.Single(d => d.IsCommand).AllowedTokens.Should().Equal(ApplianceCommandTokens.All);
    }

    [Fact]
    public void An_appliance_with_every_slot_set_keeps_every_value_across_the_wire()
    {
        var oven = new ApplianceDevice(Guid.NewGuid(), "1:4", "Oven", Online: true,
            LastUpdateUtc: new DateTimeOffset(2026, 12, 14, 18, 0, 0, TimeSpan.Zero),
            DeviceClass: ApplianceDeviceClassTokens.Oven,
            OperationalState: ApplianceOperationalStateTokens.Error,
            Command: ApplianceCommandTokens.Stop,
            Mode: "Convection bake",
            Phase: "Preheat",
            RemainingTime: 2400,
            Error: "Door open",
            IsOn: true,
            UnmappedProperties: [new CanonicalUnmappedProperty("oven.lamp", UnmappedPropertyValueType.Boolean, "true")]);

        var json = JsonSerializer.Serialize(oven, JsonSerializerOptions.Web);
        var read = JsonSerializer.Deserialize<ApplianceDevice>(json, JsonSerializerOptions.Web);

        read.Should().BeEquivalentTo(oven);
        read!.Type.Should().Be(DeviceType.Appliance);
    }
}
