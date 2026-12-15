using System.Text.Json;
using System.Text.Json.Serialization;

namespace Reeve.Contracts.Devices;

/// <summary>A reference to a logical device, the value a workflow port of type <c>Device</c> (or of a device subtype)
/// carries. Its JSON form is the device id as a string in the <c>D</c> format; JSON <c>null</c> reads as a null reference, the value of an empty
/// optional port.</summary>
/// <param name="Id">The logical device id.</param>
[JsonConverter(typeof(DeviceRefJsonConverter))]
public sealed record DeviceRef(Guid Id);

/// <summary>Reads and writes a <see cref="DeviceRef"/> as its id string in the <c>D</c> format, and refuses any other form.</summary>
public sealed class DeviceRefJsonConverter : JsonConverter<DeviceRef>
{
    /// <inheritdoc />
    public override DeviceRef Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        new(ReferenceIdJson.Read(ref reader, "Device"));

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, DeviceRef value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Id.ToString("D"));
}
