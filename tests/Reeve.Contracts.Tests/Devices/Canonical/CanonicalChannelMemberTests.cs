using System.Text.Json;
using AwesomeAssertions;
using Reeve.Contracts.Devices.Canonical;

namespace Reeve.Contracts.Tests.Devices.Canonical;

public sealed class CanonicalChannelMemberTests
{
    [Theory]
    [InlineData("outlet.channels[0].brightness", "outlet", 0, "brightness", CapabilityKind.Number, "percent")]
    [InlineData("appliance.channels[2].targetTemperature", "appliance", 2, "targetTemperature", CapabilityKind.Number, "celsius")]
    [InlineData("appliance.channels[1].temperatureLevel", "appliance", 1, "temperatureLevel", CapabilityKind.OpenEnum, null)]
    [InlineData("appliance.channels[1].isOn", "appliance", 1, "isOn", CapabilityKind.Toggle, null)]
    [InlineData("switch.channels[3].isOn", "switch", 3, "isOn", CapabilityKind.Toggle, null)]
    public void A_catalogued_channel_member_parses_and_carries_its_own_kind(
        string key, string root, int number, string member, CapabilityKind kind, string? unit)
    {
        CanonicalPropertyKey.TryParseMember(key, out var path, out var channel, out var descriptor).Should().BeTrue();

        path.Should().Be(root);
        channel.Should().Be(number);
        descriptor.Key.Should().EndWith("." + member);
        descriptor.Kind.Should().Be(kind);
        descriptor.Unit.Should().Be(unit);
    }

    [Theory]
    [InlineData("switch.channels[0].brightness")]
    [InlineData("outlet.channels[0].targetTemperature")]
    [InlineData("outlet.channels[0].label")]
    [InlineData("scenecontroller.channels[0].isOn")]
    [InlineData("light.channels[0].isOn")]
    [InlineData("outlet.channels[01].brightness")]
    [InlineData("outlet.channels[-1].brightness")]
    [InlineData("outlet.channels[].brightness")]
    [InlineData("outlet.brightness")]
    [InlineData("")]
    public void A_member_the_catalog_does_not_list_for_that_root_is_refused(string key)
    {
        CanonicalPropertyKey.TryParseMember(key, out _, out _, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("outlet.channels[0].brightness")]
    [InlineData("appliance.channels[1].targetTemperature")]
    public void The_isOn_only_parser_still_refuses_every_other_member(string key)
    {
        CanonicalPropertyKey.TryParse(key, out _, out _, out _).Should().BeFalse();
    }

    [Fact]
    public void The_isOn_only_parser_still_accepts_isOn()
    {
        CanonicalPropertyKey.TryParse("appliance.channels[4].isOn", out var path, out var channel, out var member).Should().BeTrue();

        (path, channel, member).Should().Be(("appliance", 4, "isOn"));
    }

    [Fact]
    public void The_members_of_a_device_type_without_channels_are_empty()
    {
        CanonicalChannelMembers.For(DeviceType.Light).Should().BeEmpty();
    }

    [Fact]
    public void A_channel_declaration_keeps_the_range_of_each_channel_through_the_stored_serializer()
    {
        var descriptor = new CapabilityAvailabilityDescriptor(DeviceType.Appliance,
        [
            new CapabilityAvailability("appliance.channels", CapabilityKind.Channel, true, "Channels")
            {
                Channels =
                [
                    new ChannelDeclaration(1, "cabinet-1", "Fridge")
                    {
                        Members = [new ChannelMemberDeclaration("targetTemperature", true, 1, 7, 0.5)],
                    },
                    new ChannelDeclaration(2, "cabinet-2", "Freezer")
                    {
                        Members =
                        [
                            new ChannelMemberDeclaration("targetTemperature", true, -24, -16, 1),
                            new ChannelMemberDeclaration("temperatureLevel", true, AllowedTokens: ["eco", "max"]),
                        ],
                    },
                ],
            },
        ]);

        var json = JsonSerializer.Serialize(descriptor, CapabilityDescriptorSerialization.Options);
        var read = JsonSerializer.Deserialize<CapabilityAvailabilityDescriptor>(json, CapabilityDescriptorSerialization.Options);

        read.Should().BeEquivalentTo(descriptor);
    }

    [Fact]
    public void A_channel_declaration_written_without_members_reads_as_declaring_isOn_only()
    {
        const string stored = """
            {"deviceType":1,"capabilities":[{"key":"outlet.channels","kind":5,"controllable":true,"label":"Channels",
            "channels":[{"number":0,"sourceId":"a","label":"Socket","controllable":true}]}]}
            """;

        var read = JsonSerializer.Deserialize<CapabilityAvailabilityDescriptor>(stored, CapabilityDescriptorSerialization.Options);

        read!.Capabilities.Single().Channels!.Single().Members.Should().BeNull();
    }
}
