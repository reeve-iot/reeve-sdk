using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization;
using Reeve.Contracts.Devices.Canonical;

namespace Reeve.PluginNative;

internal sealed class CanonicalDeviceConverter : JsonConverter<CanonicalDevice>
{
    internal static FrozenDictionary<DeviceType, Type> Records { get; } = new Dictionary<DeviceType, Type>
    {
        [DeviceType.Switch] = typeof(SwitchDevice),
        [DeviceType.Light] = typeof(LightDevice),
        [DeviceType.Outlet] = typeof(OutletDevice),
        [DeviceType.Sensor] = typeof(SensorDevice),
        [DeviceType.Climate] = typeof(ClimateDevice),
        [DeviceType.Cover] = typeof(CoverDevice),
        [DeviceType.Lock] = typeof(LockDevice),
        [DeviceType.Fan] = typeof(FanDevice),
        [DeviceType.SmokeCoDetector] = typeof(SmokeCoDetectorDevice),
        [DeviceType.GasDetector] = typeof(GasDetectorDevice),
        [DeviceType.Valve] = typeof(ValveDevice),
        [DeviceType.Coordinator] = typeof(CoordinatorDevice),
        [DeviceType.Siren] = typeof(SirenDevice),
        [DeviceType.Humidifier] = typeof(HumidifierDevice),
        [DeviceType.WaterHeater] = typeof(WaterHeaterDevice),
        [DeviceType.Vacuum] = typeof(VacuumDevice),
        [DeviceType.MediaPlayer] = typeof(MediaPlayerDevice),
        [DeviceType.AlarmControlPanel] = typeof(AlarmControlPanelDevice),
        [DeviceType.Camera] = typeof(CameraDevice),
        [DeviceType.SceneController] = typeof(SceneControllerDevice),
        [DeviceType.Chime] = typeof(ChimeDevice),
        [DeviceType.Appliance] = typeof(ApplianceDevice),
        [DeviceType.AirPurifier] = typeof(AirPurifierDevice),
        [DeviceType.EvCharger] = typeof(EvChargerDevice),
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, Type> RecordsByName =
        Records.ToFrozenDictionary(entry => entry.Key.ToString(), entry => entry.Value, StringComparer.Ordinal);

    public override bool CanConvert(Type typeToConvert) => typeToConvert == typeof(CanonicalDevice);

    public override CanonicalDevice Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("type", out var name)
            || name.ValueKind != JsonValueKind.String
            || !RecordsByName.TryGetValue(name.GetString()!, out var record))
        {
            throw new JsonException(
                $"A device state names its record in the member type, one of: {string.Join(", ", Records.Keys.Order())}.");
        }

        return (CanonicalDevice)root.Deserialize(options.GetTypeInfo(record))!;
    }

    public override void Write(Utf8JsonWriter writer, CanonicalDevice value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value, options.GetTypeInfo(value.GetType()));
}
