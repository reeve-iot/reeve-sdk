using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Reeve.Contracts;
using Reeve.Contracts.Devices.Canonical;

namespace Reeve.PluginNative;

/// <summary>The JSON of the native plugin contract: camel case, enums by name, <c>null</c> left out, bytes in base64, and
/// members a reader does not know are ignored.</summary>
public static class NativeJson
{
    /// <summary>The options that every record is written and read with.</summary>
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    /// <summary>The record that carries the state of each type of device, by the value of its member <c>type</c>.</summary>
    public static IReadOnlyDictionary<DeviceType, Type> DeviceRecords => CanonicalDeviceConverter.Records;

    /// <summary>The JSON contract of a record.</summary>
    /// <typeparam name="T">The record.</typeparam>
    /// <returns>The contract.</returns>
    public static JsonTypeInfo<T> Info<T>() => Options.GetTypeInfo<T>();

    /// <summary>Writes a record.</summary>
    /// <typeparam name="T">The record.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>Its JSON.</returns>
    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Info<T>());

    /// <summary>Reads a record.</summary>
    /// <typeparam name="T">The record.</typeparam>
    /// <param name="json">Its JSON; <see langword="null"/> stands for <c>{}</c>.</param>
    /// <returns>The value.</returns>
    /// <exception cref="JsonException">The text is not JSON, lacks a required member or carries a value that the record refuses.</exception>
    public static T Read<T>(string? json)
        where T : class
    {
        var info = Info<T>();
        try
        {
            return JsonSerializer.Deserialize(json ?? "{}", info)
                ?? throw new JsonException($"A {typeof(T).Name} is an object, not null.");
        }
        catch (Exception refused) when (refused is ArgumentException or NotSupportedException)
        {
            throw new JsonException(refused.Message, refused);
        }
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(NativeJsonContext.Default.Options)
        {
            TypeInfoResolver = NativeJsonContext.Default.WithAddedModifier(RequireOnlyWhatIsAlwaysWritten),
        };
        options.Converters.Add(new CanonicalDeviceConverter());
        options.Converters.Add(new DateTimeOffsetConverter());
        options.MakeReadOnly();
        return options;
    }

    private static void RequireOnlyWhatIsAlwaysWritten(JsonTypeInfo info)
    {
        foreach (var property in info.Properties)
        {
            if (property.IsGetNullable || IsKnownToTheHostOnly(info.Type, property))
            {
                property.IsRequired = false;
            }
        }
    }

    private static bool IsKnownToTheHostOnly(Type type, JsonPropertyInfo property) =>
        (type == typeof(DeviceEventOccurredEvent) && property.Name == "deviceId")
        || (type.IsSubclassOf(typeof(CanonicalDevice)) && property.Name == "id");
}
