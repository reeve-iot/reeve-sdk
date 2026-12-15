using System.Text.Json;
using AwesomeAssertions;
using Reeve.Contracts.Devices;
using Reeve.Contracts.Household;

namespace Reeve.Contracts.Tests.Devices;

public sealed class ReferenceJsonTests
{
    private static readonly Guid Id = Guid.Parse("6f1c2e4a-9b3d-4f5e-8a7c-1d2e3f4a5b6c");

    [Fact]
    public void A_device_reference_is_written_as_its_id_string_even_when_typed_as_object()
    {
        var element = JsonSerializer.SerializeToElement<object>(new DeviceRef(Id));

        element.ValueKind.Should().Be(JsonValueKind.String);
        element.GetString().Should().Be(Id.ToString("D"));
    }

    [Fact]
    public void A_room_reference_is_written_as_its_id_string_even_when_typed_as_object()
    {
        var element = JsonSerializer.SerializeToElement<object>(new RoomRef(Id));

        element.ValueKind.Should().Be(JsonValueKind.String);
        element.GetString().Should().Be(Id.ToString("D"));
    }

    [Fact]
    public void A_device_reference_reads_back_from_its_id_string()
    {
        JsonSerializer.Deserialize<DeviceRef>($"\"{Id:D}\"").Should().Be(new DeviceRef(Id));
    }

    [Fact]
    public void A_room_reference_reads_back_from_its_id_string()
    {
        JsonSerializer.Deserialize<RoomRef>($"\"{Id:D}\"").Should().Be(new RoomRef(Id));
    }

    [Fact]
    public void An_upper_case_device_id_reads_back_as_the_same_reference()
    {
        JsonSerializer.Deserialize<DeviceRef>($"\"{Id.ToString("D").ToUpperInvariant()}\"").Should().Be(new DeviceRef(Id));
    }

    [Fact]
    public void Json_null_reads_as_no_reference_for_an_empty_optional_port()
    {
        JsonSerializer.Deserialize<DeviceRef>("null").Should().BeNull();
        JsonSerializer.Deserialize<RoomRef>("null").Should().BeNull();
    }

    [Theory]
    [InlineData("{\"id\":\"6f1c2e4a-9b3d-4f5e-8a7c-1d2e3f4a5b6c\"}")]
    [InlineData("\" 6f1c2e4a-9b3d-4f5e-8a7c-1d2e3f4a5b6c \"")]
    [InlineData("\"6f1c2e4a9b3d4f5e8a7c1d2e3f4a5b6c\"")]
    [InlineData("\"kitchen lamp\"")]
    [InlineData("42")]
    public void A_device_reference_in_any_other_form_is_refused(string json)
    {
        var read = () => JsonSerializer.Deserialize<DeviceRef>(json);

        read.Should().Throw<JsonException>().WithMessage("*Device reference*");
    }

    [Theory]
    [InlineData("{\"id\":\"6f1c2e4a-9b3d-4f5e-8a7c-1d2e3f4a5b6c\"}")]
    [InlineData("\"{6f1c2e4a-9b3d-4f5e-8a7c-1d2e3f4a5b6c}\"")]
    public void A_room_reference_in_any_other_form_is_refused(string json)
    {
        var read = () => JsonSerializer.Deserialize<RoomRef>(json);

        read.Should().Throw<JsonException>().WithMessage("*Room reference*");
    }
}
