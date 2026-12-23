using System.Text.Json;
using System.Text.Json.Serialization;

namespace Reeve.PluginNative;

internal sealed class DateTimeOffsetConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var time = reader.GetDateTimeOffset();
        var text = reader.GetString()!;
        return text.IndexOf('T') is > 0 and var clock && (text.EndsWith('Z') || text.IndexOfAny(['+', '-'], clock) > 0)
            ? time
            : throw new JsonException($"The time '{text}' does not say its offset; end it with Z or with one such as +01:00.");
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) => writer.WriteStringValue(value);
}
