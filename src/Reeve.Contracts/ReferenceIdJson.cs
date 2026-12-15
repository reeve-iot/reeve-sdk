using System.Text.Json;

namespace Reeve.Contracts;

internal static class ReferenceIdJson
{
    internal static Guid Read(ref Utf8JsonReader reader, string type)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException($"A {type} reference is written as its id string.");
        }

        var text = reader.GetString();
        return Guid.TryParseExact(text, "D", out var id) && string.Equals(text, id.ToString("D"), StringComparison.OrdinalIgnoreCase)
            ? id
            : throw new JsonException($"A {type} reference is written as its id string in the D format, not '{text}'.");
    }
}
