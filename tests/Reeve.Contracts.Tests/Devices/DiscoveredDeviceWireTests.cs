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

    [Fact]
    public void A_discovered_air_purifier_crosses_the_wire_as_an_air_purifier_with_its_fan_readings_and_filters()
    {
        TypedDiscoveredDevice purifier = new DiscoveredAirPurifierDevice("1:5", "Living room", null,
            State: new DiscoveredToggleFeature("on_off", "Power", true),
            FanMode: new DiscoveredEnumFeature("fan_mode", "Fan mode", true, FanModeTokens.All),
            SpeedPercent: new DiscoveredNumericFeature("percent_setting", "Speed", true, 0, 100, 1, CanonicalUnits.Percent),
            Pm25: new DiscoveredNumericFeature("pm25", "PM2.5", false, 0, 1000, 1, CanonicalUnits.MicrogramPerCubicMeter),
            AirQuality: new DiscoveredEnumFeature("air_quality", "Air quality", false, AirQualityTokens.All),
            HepaFilterLife: new DiscoveredNumericFeature("hepa_condition", "HEPA filter", false, 0, 100, 1, CanonicalUnits.Percent),
            CarbonFilterChange: new DiscoveredEnumFeature("carbon_change", "Carbon filter", false, FilterChangeIndicationTokens.All),
            Command: new DiscoveredEnumFeature("filter_reset", "Command", true, AirPurifierCommandTokens.All));

        var json = JsonSerializer.Serialize(purifier, JsonSerializerOptions.Web);
        var read = JsonSerializer.Deserialize<TypedDiscoveredDevice>(json, JsonSerializerOptions.Web);

        JsonElement.Parse(json).GetProperty("deviceKind").GetString().Should().Be("airPurifier");
        read.Should().BeOfType<DiscoveredAirPurifierDevice>().Which.Should().BeEquivalentTo(purifier);
    }

    [Fact]
    public void An_air_purifier_is_an_air_purifier_device_whose_only_command_resets_a_filter()
    {
        var purifier = new AirPurifierDevice(Guid.NewGuid(), "1:5", "Living room", Online: true, LastUpdateUtc: null,
            IsOn: true, Percent: 40, Pm25: 12, AirQuality: AirQualityTokens.Fair,
            HepaFilterLife: 80, HepaFilterChange: FilterChangeIndicationTokens.Ok);

        purifier.Type.Should().Be(DeviceType.AirPurifier);
        CanonicalCapabilityCatalog.AirPurifier.Single(d => d.IsCommand).AllowedTokens.Should().Equal(AirPurifierCommandTokens.All);
    }

    [Fact]
    public void An_air_purifier_with_every_slot_set_keeps_every_value_across_the_wire()
    {
        var purifier = new AirPurifierDevice(Guid.NewGuid(), "1:6", "Bedroom", Online: true,
            LastUpdateUtc: new DateTimeOffset(2026, 12, 20, 8, 0, 0, TimeSpan.Zero),
            IsOn: true, FanMode: FanModeTokens.Auto, Oscillating: false, Percent: 55, PresetMode: "Sleep",
            Direction: FanDirectionTokens.Forward, Temperature: 21.5, Humidity: 45, Co2: 650, Voc: 120,
            Pm1: 3, Pm25: 7, Pm10: 11, Formaldehyde: 9, AirQualityIndex: 42, AirQuality: AirQualityTokens.Moderate,
            HepaFilterLife: 64, CarbonFilterLife: 12, HepaFilterChange: FilterChangeIndicationTokens.Ok,
            CarbonFilterChange: FilterChangeIndicationTokens.Warning, Command: AirPurifierCommandTokens.ResetCarbonFilter,
            UnmappedProperties: [new CanonicalUnmappedProperty("purifier.lamp", UnmappedPropertyValueType.Boolean, "true")]);

        var json = JsonSerializer.Serialize(purifier, JsonSerializerOptions.Web);
        var read = JsonSerializer.Deserialize<AirPurifierDevice>(json, JsonSerializerOptions.Web);

        read.Should().BeEquivalentTo(purifier);
        read!.Type.Should().Be(DeviceType.AirPurifier);
    }

    [Fact]
    public void A_discovered_ev_charger_crosses_the_wire_as_an_ev_charger_with_its_state_and_session()
    {
        TypedDiscoveredDevice charger = new DiscoveredEvChargerDevice("1:7", "Garage", null,
            State: new DiscoveredEnumFeature("state", "State", false, EvChargerStateTokens.All),
            ChargingEnabled: new DiscoveredToggleFeature("supply_state", "Charging enabled", true),
            MaximumChargeCurrent: new DiscoveredNumericFeature("max_current", "Maximum current", true, 6, 32, 1, CanonicalUnits.Ampere),
            SessionEnergy: new DiscoveredNumericFeature("session_energy", "Session energy", false, 0, null, null, CanonicalUnits.WattHour),
            Fault: new DiscoveredTextFeature("fault", "Fault", false));

        var json = JsonSerializer.Serialize(charger, JsonSerializerOptions.Web);
        var read = JsonSerializer.Deserialize<TypedDiscoveredDevice>(json, JsonSerializerOptions.Web);

        JsonElement.Parse(json).GetProperty("deviceKind").GetString().Should().Be("evCharger");
        read.Should().BeOfType<DiscoveredEvChargerDevice>().Which.Should().BeEquivalentTo(charger);
    }

    [Fact]
    public void An_ev_charger_with_every_slot_set_keeps_every_value_across_the_wire()
    {
        var charger = new EvChargerDevice(Guid.NewGuid(), "1:7", "Garage", Online: true,
            LastUpdateUtc: new DateTimeOffset(2026, 12, 20, 8, 0, 0, TimeSpan.Zero),
            State: EvChargerStateTokens.PluggedInCharging, ChargingEnabled: true, MaximumChargeCurrent: 16,
            CircuitCapacity: 32, SessionEnergy: 4200, SessionDuration: 1800, Power: 3600, Energy: 98000,
            Mode: "Manual", Fault: "over_current", StateOfCharge: 54);

        var json = JsonSerializer.Serialize(charger, JsonSerializerOptions.Web);
        var read = JsonSerializer.Deserialize<EvChargerDevice>(json, JsonSerializerOptions.Web);

        read.Should().BeEquivalentTo(charger);
        read!.Type.Should().Be(DeviceType.EvCharger);
    }

    [Fact]
    public void A_discovered_appliance_keeps_the_range_of_each_channel_across_the_wire()
    {
        TypedDiscoveredDevice fridge = new DiscoveredApplianceDevice("1:8", "Fridge", null,
            DeviceClass: new DiscoveredEnumFeature("device_class", "Class", false, [ApplianceDeviceClassTokens.Refrigerator]))
        {
            Channels =
            [
                new DiscoveredApplianceChannel(1, "Fridge")
                {
                    SourceId = "cabinet-1",
                    Members =
                    [
                        new DiscoveredChannelMember("targetTemperature", "fridge_target", "Target", true, 1, 7, 0.5),
                        new DiscoveredChannelMember("currentTemperature", "fridge_current", "Current", false),
                    ],
                },
                new DiscoveredApplianceChannel(2, "Freezer")
                {
                    Members =
                    [
                        new DiscoveredChannelMember("targetTemperature", "freezer_target", "Target", true, -24, -16, 1),
                        new DiscoveredChannelMember("temperatureLevel", "freezer_level", "Level", true, AllowedValues: ["eco", "max"]),
                        new DiscoveredChannelMember("isOn", "freezer_on", "On", false),
                    ],
                },
            ],
        };

        var json = JsonSerializer.Serialize(fridge, JsonSerializerOptions.Web);
        var read = JsonSerializer.Deserialize<TypedDiscoveredDevice>(json, JsonSerializerOptions.Web);

        read.Should().BeOfType<DiscoveredApplianceDevice>().Which.Should().BeEquivalentTo(fridge);
    }

    [Fact]
    public void An_appliance_keeps_its_channels_across_the_wire()
    {
        var fridge = new ApplianceDevice(Guid.NewGuid(), "1:8", "Fridge", Online: true, LastUpdateUtc: null,
            DeviceClass: ApplianceDeviceClassTokens.Refrigerator)
        {
            Channels =
            [
                new ApplianceChannel(1, "Fridge") { TargetTemperature = 4, CurrentTemperature = 3.8 },
                new ApplianceChannel(2, "Freezer") { TargetTemperature = -18, TemperatureLevel = "eco", IsOn = true },
            ],
        };

        var json = JsonSerializer.Serialize(fridge, JsonSerializerOptions.Web);
        var read = JsonSerializer.Deserialize<ApplianceDevice>(json, JsonSerializerOptions.Web);

        read.Should().BeEquivalentTo(fridge);
    }

    [Fact]
    public void A_discovered_camera_declares_its_light_and_the_doorbell_press()
    {
        TypedDiscoveredDevice camera = new DiscoveredCameraDevice("1:9", "Porch", null)
        {
            Light = new DiscoveredToggleFeature("light", "Light", true),
            LightBrightness = new DiscoveredNumericFeature("light_level", "Brightness", true, 0, 100, 1, CanonicalUnits.Percent),
            AvailableEventTypes = [DeviceEventTypeTokens.CameraDoorbellPressed],
        };

        var json = JsonSerializer.Serialize(camera, JsonSerializerOptions.Web);
        var read = JsonSerializer.Deserialize<TypedDiscoveredDevice>(json, JsonSerializerOptions.Web);

        read.Should().BeOfType<DiscoveredCameraDevice>().Which.Should().BeEquivalentTo(camera);
    }

    [Theory]
    [InlineData(-3)]
    [InlineData(5)]
    [InlineData(null)]
    public void A_device_event_keeps_the_steps_of_a_dial_across_the_wire(int? steps)
    {
        var payload = new DeviceEventPayload(ButtonIndex: 1) { Steps = steps };

        var json = JsonSerializer.Serialize(payload, JsonSerializerOptions.Web);
        var read = JsonSerializer.Deserialize<DeviceEventPayload>(json, JsonSerializerOptions.Web);

        read.Should().Be(payload);
    }

    [Fact]
    public void A_camera_keeps_its_light_across_the_wire()
    {
        var camera = new CameraDevice(Guid.NewGuid(), "1:9", "Porch", Online: true, LastUpdateUtc: null)
        {
            Light = true,
            LightBrightness = 70,
        };

        var json = JsonSerializer.Serialize(camera, JsonSerializerOptions.Web);
        var read = JsonSerializer.Deserialize<CameraDevice>(json, JsonSerializerOptions.Web);

        read.Should().BeEquivalentTo(camera);
    }

    [Fact]
    public void A_dimmable_outlet_channel_keeps_its_brightness_across_the_wire()
    {
        var discovered = new DiscoveredOutletDevice("1:10", "Strip", null,
            [new DiscoveredSwitchChannel(0, "Socket", "state", true)
            {
                Members = [new DiscoveredChannelMember("brightness", "level", "Brightness", true, 1, 100, 1)],
            }]);
        var outlet = new OutletDevice(Guid.NewGuid(), "1:10", "Strip", Online: true, LastUpdateUtc: null,
            [new OutletChannel(0, true) { Brightness = 35 }]);

        var discoveredRead = JsonSerializer.Deserialize<TypedDiscoveredDevice>(
            JsonSerializer.Serialize<TypedDiscoveredDevice>(discovered, JsonSerializerOptions.Web), JsonSerializerOptions.Web);
        var outletRead = JsonSerializer.Deserialize<OutletDevice>(
            JsonSerializer.Serialize(outlet, JsonSerializerOptions.Web), JsonSerializerOptions.Web);

        discoveredRead.Should().BeOfType<DiscoveredOutletDevice>().Which.Should().BeEquivalentTo(discovered);
        outletRead.Should().BeEquivalentTo(outlet);
    }

    [Fact]
    public void A_water_heater_keeps_its_boost_and_the_duration_range_across_the_wire()
    {
        TypedDiscoveredDevice discovered = new DiscoveredWaterHeaterDevice("1:11", "Boiler", null,
            IsOn: new DiscoveredToggleFeature("on", "On", true))
        {
            Boost = new DiscoveredToggleFeature("boost", "Boost", true),
            BoostDuration = new DiscoveredNumericFeature("boost_duration", "Boost duration", true, 1, 86400, 60, CanonicalUnits.Second),
        };
        var heater = new WaterHeaterDevice(Guid.NewGuid(), "1:11", "Boiler", Online: true, LastUpdateUtc: null, IsOn: true)
        {
            Boost = true,
            BoostDuration = 4294967295,
        };

        var discoveredRead = JsonSerializer.Deserialize<TypedDiscoveredDevice>(
            JsonSerializer.Serialize(discovered, JsonSerializerOptions.Web), JsonSerializerOptions.Web);
        var heaterRead = JsonSerializer.Deserialize<WaterHeaterDevice>(
            JsonSerializer.Serialize(heater, JsonSerializerOptions.Web), JsonSerializerOptions.Web);

        discoveredRead.Should().BeOfType<DiscoveredWaterHeaterDevice>().Which.Should().BeEquivalentTo(discovered);
        heaterRead.Should().BeEquivalentTo(heater);
    }

    [Fact]
    public void An_ev_charger_without_a_state_crosses_the_wire_with_no_state()
    {
        TypedDiscoveredDevice discovered = new DiscoveredEvChargerDevice("1:7", "Garage", null);
        var charger = new EvChargerDevice(Guid.NewGuid(), "1:7", "Garage", Online: true, LastUpdateUtc: null);

        var discoveredRead = JsonSerializer.Deserialize<TypedDiscoveredDevice>(
            JsonSerializer.Serialize(discovered, JsonSerializerOptions.Web), JsonSerializerOptions.Web);
        var read = JsonSerializer.Deserialize<EvChargerDevice>(
            JsonSerializer.Serialize(charger, JsonSerializerOptions.Web), JsonSerializerOptions.Web);

        discoveredRead.Should().BeOfType<DiscoveredEvChargerDevice>().Which.State.Should().BeNull();
        read!.State.Should().BeNull();
    }

    [Theory]
    [InlineData(DeviceType.EvCharger)]
    [InlineData(DeviceType.Appliance)]
    [InlineData(DeviceType.Camera)]
    [InlineData(DeviceType.WaterHeater)]
    public void A_descriptor_of_a_device_type_survives_the_stored_descriptor_serializer(DeviceType type)
    {
        var descriptor = new CapabilityAvailabilityDescriptor(type,
            CanonicalCapabilityCatalog.All[type]
                .Select(d => new CapabilityAvailability(d.Key, d.Kind, true, d.Label, d.AllowedTokens, d.Unit, d.Min, d.Max, d.Step))
                .ToArray());

        var json = JsonSerializer.Serialize(descriptor, CapabilityDescriptorSerialization.Options);
        var read = JsonSerializer.Deserialize<CapabilityAvailabilityDescriptor>(json, CapabilityDescriptorSerialization.Options);

        read.Should().BeEquivalentTo(descriptor);
    }

    [Fact]
    public void Payloads_written_before_the_new_members_still_read()
    {
        var appliance = JsonSerializer.Deserialize<ApplianceDevice>(
            """{"id":"6f9619ff-8b86-d011-b42d-00c04fc964ff","sourceId":"1:1","friendlyName":"Oven","online":true,"deviceClass":"oven"}""",
            JsonSerializerOptions.Web);
        var camera = JsonSerializer.Deserialize<CameraDevice>(
            """{"id":"6f9619ff-8b86-d011-b42d-00c04fc964ff","sourceId":"1:2","friendlyName":"Porch","online":true}""", JsonSerializerOptions.Web);
        var heater = JsonSerializer.Deserialize<WaterHeaterDevice>(
            """{"id":"6f9619ff-8b86-d011-b42d-00c04fc964ff","sourceId":"1:3","friendlyName":"Boiler","online":true,"isOn":true}""", JsonSerializerOptions.Web);
        var outlet = JsonSerializer.Deserialize<TypedDiscoveredDevice>(
            """{"deviceKind":"outlet","sourceId":"1:4","friendlyName":"Plug","channels":[{"index":0,"name":"Socket","stateKey":"state","isControllable":true}]}""",
            JsonSerializerOptions.Web);

        appliance!.Channels.Should().BeNull();
        camera!.Light.Should().BeNull();
        heater!.Boost.Should().BeNull();
        outlet.Should().BeOfType<DiscoveredOutletDevice>().Which.Channels.Should().OnlyContain(channel => channel.Members == null);
    }

    [Fact]
    public void A_media_player_keeps_its_power_across_the_wire()
    {
        TypedDiscoveredDevice discovered = new DiscoveredMediaPlayerDevice("1:12", "TV", null)
        {
            IsOn = new DiscoveredToggleFeature("power", "Power", true),
        };
        var player = new MediaPlayerDevice(Guid.NewGuid(), "1:12", "TV", Online: true, LastUpdateUtc: null) { IsOn = true };

        var discoveredRead = JsonSerializer.Deserialize<TypedDiscoveredDevice>(
            JsonSerializer.Serialize(discovered, JsonSerializerOptions.Web), JsonSerializerOptions.Web);
        var read = JsonSerializer.Deserialize<MediaPlayerDevice>(
            JsonSerializer.Serialize(player, JsonSerializerOptions.Web), JsonSerializerOptions.Web);

        discoveredRead.Should().BeOfType<DiscoveredMediaPlayerDevice>().Which.Should().BeEquivalentTo(discovered);
        read.Should().BeEquivalentTo(player);
    }
}
