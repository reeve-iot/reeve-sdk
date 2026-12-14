using AwesomeAssertions;
using Reeve.Contracts.Devices.Canonical;
using Reeve.PluginAuthoring.Building;

namespace Reeve.PluginAuthoring.Tests.Building;

public sealed class ApplianceAvailabilityTests
{
    [Fact]
    public void A_dishwasher_declares_its_programme_state_the_verbs_it_takes_and_its_countdown()
    {
        var descriptor = CanonicalAvailability.For(DeviceType.Appliance)
            .Enum("appliance.deviceClass", controllable: false, [ApplianceDeviceClassTokens.Dishwasher])
            .Enum("appliance.operationalState", controllable: false, ApplianceOperationalStateTokens.All)
            .Enum("appliance.command", controllable: true, [ApplianceCommandTokens.Start, ApplianceCommandTokens.Stop])
            .OpenEnum("appliance.mode", controllable: true, ["Normal", "Eco", "Intensive"])
            .Text("appliance.phase", controllable: false)
            .Number("appliance.remainingTime", controllable: false, min: 0, max: 14400, step: 60)
            .Text("appliance.error", controllable: false)
            .Toggle("appliance.isOn", controllable: true)
            .Build();

        descriptor.DeviceType.Should().Be(DeviceType.Appliance);
        descriptor.Capabilities.Single(c => c.Key == "appliance.command").AllowedTokens
            .Should().Equal(ApplianceCommandTokens.Start, ApplianceCommandTokens.Stop);
        var remaining = descriptor.Capabilities.Single(c => c.Key == "appliance.remainingTime");
        remaining.Unit.Should().Be(CanonicalUnits.Second);
        remaining.Max.Should().Be(14400);
        descriptor.Capabilities.Single(c => c.Key == "appliance.mode").AllowedTokens
            .Should().Equal("Normal", "Eco", "Intensive");
    }

    [Fact]
    public void Writing_a_command_issues_a_verb_and_no_verb_is_a_state_a_scene_restores()
    {
        CanonicalCapabilityRoles.TryGetDescriptor("appliance.command", out var command).Should().BeTrue();

        command.IsCommand.Should().BeTrue();
        command.RestingTokens.Should().BeNull();
    }

    [Fact]
    public void A_verb_from_another_device_type_is_refused()
    {
        var act = () => CanonicalAvailability.For(DeviceType.Appliance)
            .Enum("appliance.command", controllable: true, [ApplianceCommandTokens.Start, "return_to_base"]);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void A_countdown_beyond_the_three_days_Matter_allows_is_dropped_as_a_non_canonical_range()
    {
        var descriptor = CanonicalAvailability.For(DeviceType.Appliance)
            .Number("appliance.remainingTime", controllable: false, min: 0, max: 500_000)
            .Build();

        descriptor.Capabilities.Single().Max.Should().BeNull();
    }

    [Fact]
    public void An_electricity_tariff_is_a_sensor_whose_price_is_per_kilowatt_hour_in_the_named_currency()
    {
        var descriptor = CanonicalAvailability.For(DeviceType.Sensor)
            .Number("sensor.energyPrice", controllable: false)
            .Text("sensor.energyPriceCurrency", controllable: false)
            .Build();

        descriptor.Capabilities.Single(c => c.Key == "sensor.energyPrice").Unit
            .Should().Be(CanonicalUnits.CurrencyPerKilowattHour);
        descriptor.Capabilities.Single(c => c.Key == "sensor.energyPriceCurrency").Kind
            .Should().Be(CapabilityKind.Text);
    }

    [Fact]
    public void Every_canonical_appliance_class_can_be_declared_and_no_other_is_accepted()
    {
        var descriptor = CanonicalAvailability.For(DeviceType.Appliance)
            .Enum("appliance.deviceClass", controllable: false, ApplianceDeviceClassTokens.All)
            .Build();
        var extractorHood = () => CanonicalAvailability.For(DeviceType.Appliance)
            .Enum("appliance.deviceClass", controllable: false, ["extractor_hood"]);

        descriptor.Capabilities.Single().AllowedTokens.Should().Equal(ApplianceDeviceClassTokens.All);
        extractorHood.Should().Throw<ArgumentException>();
    }
}
