using System.Text.Json;
using System.Text.Json.Serialization;

namespace Reeve.Contracts.Household;

/// <summary>A reference to a room, the value a workflow port of type <c>Room</c> carries. Its JSON form is the room id as
/// a string in the <c>D</c> format; JSON <c>null</c> reads as a null reference, the value of an empty
/// optional port.</summary>
/// <param name="Id">The room id.</param>
[JsonConverter(typeof(RoomRefJsonConverter))]
public sealed record RoomRef(Guid Id);

/// <summary>Reads and writes a <see cref="RoomRef"/> as its id string in the <c>D</c> format, and refuses any other form.</summary>
public sealed class RoomRefJsonConverter : JsonConverter<RoomRef>
{
    /// <inheritdoc />
    public override RoomRef Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        new(ReferenceIdJson.Read(ref reader, "Room"));

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, RoomRef value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Id.ToString("D"));
}
