using System.Text.Json;
using AwesomeAssertions;
using Reeve.Contracts.Devices.Canonical;
using Reeve.PluginAbstractions;

namespace Reeve.PluginNative.Tests;

public sealed class NativeJsonTests
{
    [Fact]
    public void What_is_null_is_left_out() =>
        NativeJson.Write(new HealthReport(PluginHealthStatus.Healthy)).Should().Be("""{"status":"Healthy"}""");

    [Fact]
    public void No_text_stands_for_an_empty_object() =>
        NativeJson.Read<Empty>(null).Should().Be(Empty.Value);

    [Fact]
    public void A_member_the_reader_does_not_know_is_ignored() =>
        NativeJson.Read<DeviceRemovedRequest>("""{"sourceId":"a","since":"later"}""").SourceId.Should().Be("a");

    [Theory]
    [InlineData("""{"online":true}""", "sourceId")]
    [InlineData("""{"sourceId":null,"online":true}""", "sourceId")]
    [InlineData("""{"sourceId":"a"}""", "online")]
    public void A_missing_member_is_refused_by_name(string json, string member)
    {
        var read = () => NativeJson.Read<DeviceAvailabilityRequest>(json);

        read.Should().Throw<JsonException>().WithMessage($"*{member}*");
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{")]
    public void A_text_that_is_no_object_is_refused(string json)
    {
        var read = () => NativeJson.Read<Empty>(json);

        read.Should().Throw<JsonException>();
    }

    [Fact]
    public void A_value_the_record_refuses_is_a_failure_of_the_json()
    {
        var read = () => NativeJson.Read<PluginAbstractions.Repairs.IssueReport>(
            """{"code":"a","severity":"Info","message":"b","docsUrl":"http://example.com"}""");

        read.Should().Throw<JsonException>().WithMessage("*HTTPS*");
    }

    [Fact]
    public void A_discovered_device_names_its_kind_anywhere_and_leaves_out_what_it_has_not()
    {
        var request = NativeJson.Read<DeviceDiscoveredRequest>(
            """{"device":{"sourceId":"a","friendlyName":"Lamp","state":{"stateKey":"on","displayName":"On","isControllable":true},"deviceKind":"light"}}""");

        request.Device.Should().BeOfType<DiscoveredLightDevice>().Which.State.StateKey.Should().Be("on");
    }

    [Fact]
    public void A_state_names_its_type_anywhere_and_needs_no_id_or_time()
    {
        var request = NativeJson.Read<DeviceStateRequest>(
            """{"sourceId":"a","state":{"sourceId":"a","friendlyName":"Lamp","online":true,"channels":[{"index":1,"isOn":true}],"type":"Switch"}}""");

        request.State.Should().BeOfType<SwitchDevice>().Which.Channels.Should().ContainSingle(channel => channel.IsOn == true);
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"type":"Toaster"}""")]
    [InlineData("""{"type":"Unknown"}""")]
    [InlineData("""{"type":3}""")]
    [InlineData("""{"type":"3"}""")]
    [InlineData("""{"type":"Light,Switch"}""")]
    [InlineData("""[]""")]
    public void A_state_without_a_known_type_is_refused(string state)
    {
        var read = () => NativeJson.Read<DeviceStateRequest>($$"""{"sourceId":"a","state":{{state}} }""");

        read.Should().Throw<JsonException>().WithMessage("*one of: *Switch*");
    }

    [Theory]
    [InlineData("2026-01-31T12:00:00Z")]
    [InlineData("2026-01-31T13:00:00+01:00")]
    [InlineData("2026-01-31T07:00:00.000-05:00")]
    public void A_time_with_its_offset_is_read(string time) =>
        NativeJson.Read<SettingsConfigSaveRequest>(ConfigSavedAt(time)).UpdatedAtUtc
            .Should().Be(new DateTimeOffset(2026, 1, 31, 12, 0, 0, TimeSpan.Zero));

    [Theory]
    [InlineData("2026-01-31T12:00:00")]
    [InlineData("2026-01-31")]
    public void A_time_without_its_offset_is_refused(string time)
    {
        var read = () => NativeJson.Read<SettingsConfigSaveRequest>(ConfigSavedAt(time));

        read.Should().Throw<JsonException>().WithMessage("*offset*");
    }

    private static string ConfigSavedAt(string time) =>
        $$"""{"instanceId":"6e1ca1f8-6d0c-4ddc-9f6d-5d7a4d1f8a11","config":{},"updatedAtUtc":"{{time}}"}""";

    [Theory]
    [MemberData(nameof(StateTypes))]
    public void Every_type_of_device_has_a_state_record(DeviceType type)
    {
        var read = () => NativeJson.Read<DeviceStateRequest>($$"""{"sourceId":"a","state":{"type":"{{type}}"} }""");

        read.Should().Throw<JsonException>().WithMessage($"*{type}Device*sourceId*");
    }

    public static TheoryData<DeviceType> StateTypes() =>
        new(Enum.GetValues<DeviceType>().Where(type => type is not DeviceType.Unknown));

    [Theory]
    [InlineData("""{ "device": { "sourceId": "lamp", "friendlyName": "Lamp" } }""")]
    [InlineData("""{ "device": { "deviceKind": "teleporter", "sourceId": "lamp", "friendlyName": "Lamp" } }""")]
    public void A_device_without_a_known_kind_is_refused_as_json(string json)
    {
        var read = () => NativeJson.Read<DeviceDiscoveredRequest>(json);

        read.Should().Throw<JsonException>();
    }
}
