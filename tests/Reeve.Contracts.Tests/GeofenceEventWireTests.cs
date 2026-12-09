using System.Text.Json;
using System.Text.Json.Serialization;
using AwesomeAssertions;
using Reeve.PluginAbstractions;

namespace Reeve.Contracts.Tests;

public sealed class GeofenceEventWireTests
{
    private static readonly GeofenceEvent Leaving = new(Guid.Parse("8a5c3f0e-4b1d-4f7a-9c2e-6d0b1a2c3e4f"), "Home", GeofenceEventType.Leave);

    [Fact]
    public void A_source_generated_context_writes_the_event_type_by_name_like_the_reflection_serializer()
    {
        var generated = JsonSerializer.Serialize(Leaving, GeofenceWireContext.Default.GeofenceEvent);
        var reflected = JsonSerializer.Serialize(Leaving, JsonSerializerOptions.Web);

        generated.Should().Be(reflected);
        JsonDocument.Parse(generated).RootElement.GetProperty("eventType").GetString().Should().Be("Leave");
    }

    [Theory]
    [InlineData("\"Enter\"", GeofenceEventType.Enter)]
    [InlineData("\"Leave\"", GeofenceEventType.Leave)]
    [InlineData("1", GeofenceEventType.Leave)]
    public void A_source_generated_context_reads_the_event_type_the_reflection_serializer_reads(string token, GeofenceEventType expected)
    {
        var json = $$"""{"geofenceId":"{{Leaving.GeofenceId}}","geofenceName":"Home","eventType":{{token}}}""";

        var generated = JsonSerializer.Deserialize(json, GeofenceWireContext.Default.GeofenceEvent);
        var reflected = JsonSerializer.Deserialize<GeofenceEvent>(json, JsonSerializerOptions.Web);

        generated!.EventType.Should().Be(expected);
        reflected!.EventType.Should().Be(expected);
    }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(GeofenceEvent))]
internal sealed partial class GeofenceWireContext : JsonSerializerContext;
