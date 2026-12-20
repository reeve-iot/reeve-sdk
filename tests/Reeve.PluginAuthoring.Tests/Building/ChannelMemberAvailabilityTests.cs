using AwesomeAssertions;
using Reeve.Contracts.Devices.Canonical;
using Reeve.PluginAbstractions;
using Reeve.PluginAuthoring.Building;

namespace Reeve.PluginAuthoring.Tests.Building;

public sealed class ChannelMemberAvailabilityTests
{
    private static CapabilityAvailabilityDescriptor Declare(DeviceType type, string key, params ChannelDeclaration[] channels) =>
        CanonicalAvailability.For(type).Channels(key, true, channels).Build();

    [Fact]
    public void A_channel_without_members_has_exactly_is_on()
    {
        var descriptor = Declare(DeviceType.Outlet, "outlet.channels", new ChannelDeclaration(0, "a", "Socket"));

        descriptor.Capabilities.Single().Channels!.Single().Members.Should().BeNull();
    }

    [Fact]
    public void A_channel_with_members_lists_is_on_and_each_member_keeps_its_own_range()
    {
        var descriptor = Declare(DeviceType.Appliance, "appliance.channels",
            new ChannelDeclaration(1, "c1", "Fridge")
            {
                Members = [new("isOn", true), new("targetTemperature", true, 1, 7, 0.5)],
            },
            new ChannelDeclaration(2, "c2", "Freezer")
            {
                Members = [new("isOn", true), new("targetTemperature", true, -24, -16, 1)],
            });

        var channels = descriptor.Capabilities.Single().Channels!;
        channels[0].Members!.Single(m => m.Member == "targetTemperature").Max.Should().Be(7);
        channels[1].Members!.Single(m => m.Member == "targetTemperature").Min.Should().Be(-24);
    }

    [Fact]
    public void A_channel_that_lists_members_but_no_is_on_must_not_be_controllable()
    {
        var cabinet = new ChannelDeclaration(1, "c1", "Cabinet", Controllable: false)
        {
            Members = [new("targetTemperature", true, 1, 7)],
        };

        Declare(DeviceType.Appliance, "appliance.channels", cabinet).Capabilities.Should().NotBeEmpty();

        var act = () => Declare(DeviceType.Appliance, "appliance.channels", cabinet with { Controllable = true });
        act.Should().Throw<ArgumentException>().WithMessage("*no isOn*");
    }

    [Fact]
    public void An_is_on_entry_must_agree_with_the_controllability_of_the_channel()
    {
        var act = () => Declare(DeviceType.Appliance, "appliance.channels",
            new ChannelDeclaration(1, "c1", "Zone", Controllable: true) { Members = [new("isOn", false)] });

        act.Should().Throw<ArgumentException>().WithMessage("*isOn*controllable*");
    }

    [Fact]
    public void A_member_listed_twice_is_refused()
    {
        var act = () => Declare(DeviceType.Appliance, "appliance.channels",
            new ChannelDeclaration(1, "c1", "Zone") { Members = [new("isOn", true), new("targetTemperature", true), new("targetTemperature", true)] });

        act.Should().Throw<ArgumentException>().WithMessage("*twice*");
    }

    [Fact]
    public void A_member_the_catalog_does_not_list_for_the_device_type_is_refused()
    {
        var dimmable = new ChannelDeclaration(0, "a", "Socket") { Members = [new("isOn", true), new("brightness", true, 1, 100)] };

        Declare(DeviceType.Outlet, "outlet.channels", dimmable).Capabilities.Should().NotBeEmpty();

        var act = () => Declare(DeviceType.Switch, "switch.channels", dimmable);
        act.Should().Throw<ArgumentException>().WithMessage("*brightness*");
    }

    [Fact]
    public void A_member_range_is_checked_like_a_number_capability()
    {
        var inverted = () => Declare(DeviceType.Outlet, "outlet.channels",
            new ChannelDeclaration(0, "a", "Socket") { Members = [new("isOn", true), new("brightness", true, 90, 10)] });
        inverted.Should().Throw<ArgumentOutOfRangeException>();

        var descriptor = Declare(DeviceType.Outlet, "outlet.channels",
            new ChannelDeclaration(0, "a", "Socket") { Members = [new("isOn", true), new("brightness", true, -5, 500, 1)] });

        var brightness = descriptor.Capabilities.Single().Channels!.Single().Members!.Single(m => m.Member == "brightness");
        (brightness.Min, brightness.Max, brightness.Step).Should().Be((null, null, null));
    }

    [Fact]
    public void A_discovered_outlet_channel_takes_is_on_from_its_state_key_and_refuses_an_is_on_entry()
    {
        var dimmable = new DiscoveredSwitchChannel(0, "Socket", "state", true)
        {
            Members = [new DiscoveredChannelMember("brightness", "level", "Brightness", true, 1, 100)],
        };

        var declaration = dimmable.ToChannelDeclaration();
        declaration.Members!.Select(m => m.Member).Should().Equal("isOn", "brightness");
        Declare(DeviceType.Outlet, "outlet.channels", declaration).Capabilities.Should().NotBeEmpty();

        var act = () => (dimmable with
        {
            Members = [new DiscoveredChannelMember("isOn", "on", "On", true)],
        }).ToChannelDeclaration();
        act.Should().Throw<ArgumentException>().WithMessage("*isOn*");
    }

    [Fact]
    public void A_discovered_switch_channel_without_members_declares_nothing_beyond_is_on()
    {
        new DiscoveredSwitchChannel(0, "Gang", "state", false).ToChannelDeclaration()
            .Should().BeEquivalentTo(new ChannelDeclaration(0, null, "Gang", false));
    }

    [Fact]
    public void A_discovered_appliance_channel_has_is_on_only_as_a_member()
    {
        var zone = new DiscoveredApplianceChannel(1, "Front left")
        {
            Members =
            [
                new DiscoveredChannelMember("isOn", "zone_on", "On", true),
                new DiscoveredChannelMember("temperatureLevel", "zone_level", "Level", true, AllowedValues: ["low", "high"]),
            ],
        };
        var cabinet = new DiscoveredApplianceChannel(2, "Cabinet")
        {
            Members = [new DiscoveredChannelMember("currentTemperature", "t", "Temperature", false)],
        };

        zone.ToChannelDeclaration().Controllable.Should().BeTrue();
        cabinet.ToChannelDeclaration().Controllable.Should().BeFalse();
        cabinet.ToChannelDeclaration().Members!.Select(m => m.Member).Should().Equal("currentTemperature");
        new DiscoveredApplianceChannel(3, "Bare").ToChannelDeclaration().Members.Should().BeEmpty();
        Declare(DeviceType.Appliance, "appliance.channels", zone.ToChannelDeclaration(), cabinet.ToChannelDeclaration())
            .Capabilities.Should().NotBeEmpty();
    }

    [Fact]
    public void A_toggle_media_player_power_is_declarable()
    {
        var act = () => CanonicalAvailability.For(DeviceType.MediaPlayer).Toggle("mediaplayer.isOn", true);

        act.Should().NotThrow();
    }

    [Theory]
    [InlineData("appliance.channels[1].currentTemperature", false, CapabilityRole.Reading)]
    [InlineData("appliance.channels[1].currentTemperature", true, CapabilityRole.Reading)]
    [InlineData("outlet.channels[0].brightness", true, CapabilityRole.Control)]
    [InlineData("outlet.channels[0].brightness", false, CapabilityRole.Reading)]
    public void A_channel_member_key_resolves_to_the_role_of_its_catalog_entry(string key, bool controllable, CapabilityRole role)
    {
        CanonicalCapabilityRoles.Resolve(key, controllable).Should().Be(role);
    }

    [Theory]
    [InlineData(true, CapabilityRole.Control)]
    [InlineData(false, CapabilityRole.Reading)]
    public void An_appliance_zone_is_on_resolves_by_whether_the_zone_is_controllable(bool controllable, CapabilityRole role)
    {
        CanonicalCapabilityRoles.Resolve("appliance.channels[1].isOn", controllable).Should().Be(role);
    }
}
