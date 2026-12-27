using System.Text.Json.Serialization;

namespace Reeve.PluginAbstractions;

/// <summary>A discovered device, as a closed polymorphic hierarchy. The discriminator is <c>deviceKind</c>, not
/// <c>deviceClass</c> (a cover feature owns that name), and its strings are an APPEND-ONLY closed set. Report only the
/// subtypes declared here: a subclass of a plugin's own is stored as an Unknown device.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "deviceKind")]
[JsonDerivedType(typeof(DiscoveredSwitchDevice), "switch")]
[JsonDerivedType(typeof(DiscoveredLightDevice), "light")]
[JsonDerivedType(typeof(DiscoveredOutletDevice), "outlet")]
[JsonDerivedType(typeof(DiscoveredSensorDevice), "sensor")]
[JsonDerivedType(typeof(DiscoveredClimateDevice), "climate")]
[JsonDerivedType(typeof(DiscoveredCoverDevice), "cover")]
[JsonDerivedType(typeof(DiscoveredLockDevice), "lock")]
[JsonDerivedType(typeof(DiscoveredFanDevice), "fan")]
[JsonDerivedType(typeof(DiscoveredSmokeCoDetectorDevice), "smokeCoDetector")]
[JsonDerivedType(typeof(DiscoveredGasDetectorDevice), "gasDetector")]
[JsonDerivedType(typeof(DiscoveredValveDevice), "valve")]
[JsonDerivedType(typeof(DiscoveredHumidifierDevice), "humidifier")]
[JsonDerivedType(typeof(DiscoveredWaterHeaterDevice), "waterHeater")]
[JsonDerivedType(typeof(DiscoveredSirenDevice), "siren")]
[JsonDerivedType(typeof(DiscoveredMediaPlayerDevice), "mediaPlayer")]
[JsonDerivedType(typeof(DiscoveredAlarmControlPanelDevice), "alarmControlPanel")]
[JsonDerivedType(typeof(DiscoveredSceneControllerDevice), "sceneController")]
[JsonDerivedType(typeof(DiscoveredCoordinatorDevice), "coordinator")]
[JsonDerivedType(typeof(DiscoveredVacuumDevice), "vacuum")]
[JsonDerivedType(typeof(DiscoveredCameraDevice), "camera")]
[JsonDerivedType(typeof(DiscoveredChimeDevice), "chime")]
[JsonDerivedType(typeof(DiscoveredApplianceDevice), "appliance")]
[JsonDerivedType(typeof(DiscoveredAirPurifierDevice), "airPurifier")]
[JsonDerivedType(typeof(DiscoveredEvChargerDevice), "evCharger")]
[JsonDerivedType(typeof(DiscoveredUnknownDevice), "unknown")]
public abstract record TypedDiscoveredDevice(
    string SourceId,
    string FriendlyName,
    string? SourceTopic = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null)
{
    /// <summary>Source/channel mappings applied when this discovery replaces an earlier source model.</summary>
    public IReadOnlyList<SourceChannelReplacement>? Replacements { get; init; }
}

public sealed record DiscoveredSwitchDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    IReadOnlyCollection<DiscoveredSwitchChannel> Channels,
    DiscoveredToggleFeature? Backlight = null,
    DiscoveredEnumFeature? PowerOnBehavior = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null,
    DiscoveredEnumFeature? ChildLock = null,
    DiscoveredEnumFeature? IndicatorMode = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties);

public sealed record DiscoveredLightDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredToggleFeature State,
    DiscoveredNumericFeature? Brightness = null,
    DiscoveredNumericFeature? ColorTemperature = null,
    DiscoveredColorFeature? Color = null,
    DiscoveredEnumFeature? Effect = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null,
    DiscoveredNumericFeature? Transition = null,
    DiscoveredEnumFeature? ColorMode = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties)
{
    /// <summary>Effect speed feature.</summary>
    public DiscoveredNumericFeature? EffectSpeed { get; init; }

    /// <summary>Music-mode switch.</summary>
    public DiscoveredToggleFeature? MusicMode { get; init; }

    /// <summary>Music-effect list.</summary>
    public DiscoveredEnumFeature? MusicEffect { get; init; }
}

public sealed record DiscoveredOutletDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    IReadOnlyCollection<DiscoveredSwitchChannel> Channels,
    DiscoveredNumericFeature? PowerWatts = null,
    DiscoveredNumericFeature? VoltageVolts = null,
    DiscoveredNumericFeature? CurrentAmperes = null,
    DiscoveredNumericFeature? EnergyKWh = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null,
    DiscoveredToggleFeature? Backlight = null,
    DiscoveredEnumFeature? PowerOnBehavior = null,
    DiscoveredEnumFeature? ChildLock = null,
    DiscoveredEnumFeature? IndicatorMode = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties);

public sealed record DiscoveredSensorDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredNumericFeature? Temperature = null,
    DiscoveredNumericFeature? Humidity = null,
    DiscoveredNumericFeature? Illuminance = null,
    DiscoveredToggleFeature? MotionDetected = null,
    DiscoveredToggleFeature? BatteryLow = null,
    DiscoveredNumericFeature? BatteryLevel = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null,
    DiscoveredToggleFeature? ContactOpen = null,
    DiscoveredNumericFeature? Co2 = null,
    DiscoveredNumericFeature? Voc = null,
    DiscoveredNumericFeature? Pm1 = null,
    DiscoveredNumericFeature? Pm25 = null,
    DiscoveredNumericFeature? Pm10 = null,
    DiscoveredNumericFeature? Formaldehyde = null,
    DiscoveredNumericFeature? AirQualityIndex = null,
    DiscoveredNumericFeature? SoilMoisture = null,
    DiscoveredNumericFeature? Noise = null,
    DiscoveredNumericFeature? UvIndex = null,
    DiscoveredNumericFeature? Power = null,
    DiscoveredNumericFeature? Energy = null,
    DiscoveredNumericFeature? Voltage = null,
    DiscoveredNumericFeature? Current = null,
    DiscoveredToggleFeature? OccupancyDetected = null,
    DiscoveredToggleFeature? PresenceDetected = null,
    DiscoveredToggleFeature? LeakDetected = null,
    DiscoveredToggleFeature? VibrationDetected = null,
    DiscoveredToggleFeature? TamperDetected = null,
    DiscoveredToggleFeature? GasDetected = null,
    DiscoveredNumericFeature? Pressure = null,
    DiscoveredNumericFeature? LinkQuality = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties)
{
    /// <summary>Flow rate feature.</summary>
    public DiscoveredNumericFeature? Flow { get; init; }

    /// <summary>Carbon monoxide feature.</summary>
    public DiscoveredNumericFeature? CarbonMonoxide { get; init; }

    /// <summary>Nitrogen dioxide feature.</summary>
    public DiscoveredNumericFeature? NitrogenDioxide { get; init; }

    /// <summary>Ozone feature.</summary>
    public DiscoveredNumericFeature? Ozone { get; init; }

    /// <summary>Radon feature.</summary>
    public DiscoveredNumericFeature? Radon { get; init; }

    /// <summary>Rain detection feature.</summary>
    public DiscoveredToggleFeature? RainDetected { get; init; }

    /// <summary>Water freeze detection feature.</summary>
    public DiscoveredToggleFeature? FreezeDetected { get; init; }

    /// <summary>Electricity price feature, per kilowatt-hour in the currency <see cref="EnergyPriceCurrency"/> names.</summary>
    public DiscoveredNumericFeature? EnergyPrice { get; init; }

    /// <summary>The ISO 4217 alphabetic code of the energy price's currency.</summary>
    public DiscoveredTextFeature? EnergyPriceCurrency { get; init; }
}

public sealed record DiscoveredClimateDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredNumericFeature? CurrentTemperature = null,
    DiscoveredNumericFeature? TargetTemperature = null,
    DiscoveredEnumFeature? Mode = null,
    DiscoveredEnumFeature? RunningState = null,
    DiscoveredNumericFeature? LocalTemperatureCalibration = null,
    DiscoveredEnumFeature? Preset = null,
    DiscoveredNumericFeature? Position = null,
    DiscoveredToggleFeature? BatteryLow = null,
    DiscoveredTextFeature? WorkdaysSchedule = null,
    DiscoveredTextFeature? HolidaysSchedule = null,
    DiscoveredEnumFeature? ChildLock = null,
    DiscoveredEnumFeature? AwayMode = null,
    DiscoveredEnumFeature? AutoLock = null,
    DiscoveredEnumFeature? WindowDetection = null,
    DiscoveredNumericFeature? EcoTemperature = null,
    DiscoveredNumericFeature? ComfortTemperature = null,
    DiscoveredNumericFeature? AwayPresetTemperature = null,
    DiscoveredNumericFeature? BoostTime = null,
    DiscoveredNumericFeature? AwayPresetDays = null,
    DiscoveredEnumFeature? Week = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null,
    DiscoveredNumericFeature? HeatingSetpoint = null,
    DiscoveredNumericFeature? CoolingSetpoint = null,
    DiscoveredNumericFeature? CurrentHumidity = null,
    DiscoveredNumericFeature? TargetHumidity = null,
    DiscoveredEnumFeature? FanMode = null,
    DiscoveredEnumFeature? SwingMode = null,
    DiscoveredEnumFeature? SwingHorizontalMode = null,
    DiscoveredNumericFeature? BatteryLevel = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties);

public sealed record DiscoveredCoverDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredNumericFeature Position,
    DiscoveredEnumFeature? StateControl = null,
    DiscoveredToggleFeature? Moving = null,
    DiscoveredNumericFeature? TiltAngle = null,
    DiscoveredToggleFeature? BatteryLow = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null,
    DiscoveredNumericFeature? TiltPercent = null,
    DiscoveredEnumFeature? DeviceClass = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties);

public sealed record DiscoveredLockDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredEnumFeature LockState,
    DiscoveredNumericFeature? BatteryLevel = null,
    DiscoveredToggleFeature? BatteryLow = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null,
    DiscoveredEnumFeature? DoorState = null,
    DiscoveredTextFeature? ChangedBy = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties);

public sealed record DiscoveredFanDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredToggleFeature State,
    DiscoveredEnumFeature? FanMode = null,
    DiscoveredToggleFeature? Oscillating = null,
    DiscoveredToggleFeature? BatteryLow = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null,
    DiscoveredNumericFeature? SpeedPercent = null,
    DiscoveredEnumFeature? PresetMode = null,
    DiscoveredEnumFeature? Direction = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties);

public sealed record DiscoveredSmokeCoDetectorDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredToggleFeature? Smoke = null,
    DiscoveredToggleFeature? CarbonMonoxide = null,
    DiscoveredNumericFeature? CoPpm = null,
    DiscoveredToggleFeature? TestMode = null,
    DiscoveredNumericFeature? BatteryLevel = null,
    DiscoveredToggleFeature? BatteryLow = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null,
    DiscoveredToggleFeature? EndOfLife = null,
    DiscoveredToggleFeature? FaultDetected = null,
    DiscoveredToggleFeature? Muted = null,
    DiscoveredEnumFeature? Sensitivity = null,
    DiscoveredEnumFeature? AlarmState = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties);

public sealed record DiscoveredGasDetectorDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredToggleFeature? GasDetected = null,
    DiscoveredNumericFeature? GasConcentration = null,
    DiscoveredToggleFeature? TestMode = null,
    DiscoveredNumericFeature? BatteryLevel = null,
    DiscoveredToggleFeature? BatteryLow = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null,
    DiscoveredToggleFeature? EndOfLife = null,
    DiscoveredToggleFeature? FaultDetected = null,
    DiscoveredToggleFeature? Muted = null,
    DiscoveredEnumFeature? Sensitivity = null,
    DiscoveredEnumFeature? AlarmState = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties);

/// <summary>Discovery record for a water / gas / fluid valve (open/close actuator).</summary>
public sealed record DiscoveredValveDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredToggleFeature IsOpen,
    DiscoveredEnumFeature? State = null,
    DiscoveredNumericFeature? Position = null,
    DiscoveredToggleFeature? BatteryLow = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties);

/// <summary>A humidifier or dehumidifier, discriminated by <c>DeviceClass</c>. <c>IsOn</c> is mandatory;
/// every other slot is declared only when the device exposes it.</summary>
public sealed record DiscoveredHumidifierDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredToggleFeature IsOn,
    DiscoveredNumericFeature? CurrentHumidity = null,
    DiscoveredNumericFeature? TargetHumidity = null,
    DiscoveredEnumFeature? Mode = null,
    DiscoveredEnumFeature? DeviceClass = null,
    DiscoveredToggleFeature? BatteryLow = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties);

/// <summary>A water heater or boiler. <c>IsOn</c> is mandatory; every other slot is declared only when the
/// device exposes it.</summary>
public sealed record DiscoveredWaterHeaterDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredToggleFeature IsOn,
    DiscoveredNumericFeature? CurrentTemperature = null,
    DiscoveredNumericFeature? TargetTemperature = null,
    DiscoveredEnumFeature? Mode = null,
    DiscoveredToggleFeature? AwayMode = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties)
{
    /// <summary>Starts and cancels a boost. Declared only together with <see cref="BoostDuration"/>.</summary>
    public DiscoveredToggleFeature? Boost { get; init; }

    /// <summary>How long a started boost lasts, with the range the device accepts.</summary>
    public DiscoveredNumericFeature? BoostDuration { get; init; }
}

/// <summary>A siren or alarm sounder. When <see cref="WarningComposite"/> is set, the slot StateKeys name
/// SUB-properties the driver must read and write nested under <see cref="WarningWrapperKey"/>.</summary>
public sealed record DiscoveredSirenDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredToggleFeature IsOn,
    DiscoveredEnumFeature? Tone = null,
    DiscoveredNumericFeature? Volume = null,
    DiscoveredNumericFeature? Duration = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null,
    DiscoveredToggleFeature? Strobe = null,
    bool WarningComposite = false,
    string WarningWrapperKey = "warning")
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties);

/// <summary>A media player or streamer. Every slot is optional; a producer that supports transport declares
/// <c>Command</c>, which is what makes the descriptor expose the buttons.</summary>
public sealed record DiscoveredMediaPlayerDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredEnumFeature? State = null,
    DiscoveredNumericFeature? Volume = null,
    DiscoveredToggleFeature? IsMuted = null,
    DiscoveredEnumFeature? Source = null,
    DiscoveredEnumFeature? SoundMode = null,
    DiscoveredTextFeature? MediaTitle = null,
    DiscoveredTextFeature? MediaArtist = null,
    DiscoveredEnumFeature? Command = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null,
    DiscoveredNumericFeature? Position = null,
    DiscoveredNumericFeature? Duration = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties)
{
    /// <summary>Switches the player on and off.</summary>
    public DiscoveredToggleFeature? IsOn { get; init; }
}

/// <summary>An intruder-alarm control panel. There is deliberately no code/PIN slot: the code is a secret
/// routed through the raw-property escape hatch, never the typed command contract.</summary>
public sealed record DiscoveredAlarmControlPanelDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredEnumFeature State,
    DiscoveredToggleFeature? BatteryLow = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties);

/// <summary>A scene controller or button remote: momentary events only, no controllable state slots. A
/// channel's <c>Index</c> is the 0-based ButtonIndex carried on the events of that button or dial.</summary>
public sealed record DiscoveredSceneControllerDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    IReadOnlyList<string> AvailableEventTypes,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null,
    DiscoveredNumericFeature? BatteryLevel = null,
    DiscoveredToggleFeature? BatteryLow = null,
    IReadOnlyList<DiscoveredSceneControllerChannel>? Channels = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties)
{
    /// <summary>The dial last turned or pressed, as its position, counted from 1, among the channels that are dials, in
    /// the order of <see cref="Channels"/>. Read-only, and declared only by a remote with dials. It is the last used
    /// dial, not the selected one: a remote may change its selected dial without reporting it.</summary>
    public DiscoveredNumericFeature? LastUsedDial { get; init; }
}

public sealed record DiscoveredCoordinatorDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredTextFeature? FirmwareVersion = null,
    DiscoveredTextFeature? NetworkAddress = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties);

/// <summary>A robot vacuum; all slots optional. <c>Activity</c> is the read-only lifecycle state, while
/// <c>Command</c> is the writable momentary-verb set.</summary>
public sealed record DiscoveredVacuumDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredEnumFeature? Activity = null,
    DiscoveredEnumFeature? Command = null,
    DiscoveredEnumFeature? FanSpeed = null,
    DiscoveredNumericFeature? BatteryLevel = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties)
{
    /// <summary>The rooms this vacuum can be asked to clean.</summary>
    public DiscoveredTokenSetFeature? SelectedAreas { get; init; }

    /// <summary>The room underway, read-only however the driver declares it.</summary>
    public DiscoveredEnumFeature? CurrentArea { get; init; }
}

public sealed record DiscoveredUnknownDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties);

/// <summary>A discovered camera. Which members a driver declares IS the per-instance availability descriptor:
/// the canonical type says what a camera COULD have, this says what THIS one does.</summary>
public sealed record DiscoveredCameraDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredEnumFeature? StreamState = null,
    DiscoveredToggleFeature? Motion = null,
    DiscoveredToggleFeature? MotionDetection = null,
    DiscoveredNumericFeature? MotionSensitivity = null,
    DiscoveredToggleFeature? PrivacyShutter = null,
    DiscoveredToggleFeature? LivestreamPrivacy = null,
    DiscoveredToggleFeature? RecordingPrivacy = null,
    DiscoveredToggleFeature? Recording = null,
    DiscoveredToggleFeature? SnapshotRecording = null,
    DiscoveredEnumFeature? NightVision = null,
    DiscoveredEnumFeature? NightVisionIllumination = null,
    DiscoveredToggleFeature? HdrMode = null,
    DiscoveredToggleFeature? ImageFlipHorizontal = null,
    DiscoveredToggleFeature? ImageFlipVertical = null,
    DiscoveredNumericFeature? ImageRotation = null,
    DiscoveredNumericFeature? FrameRate = null,
    DiscoveredNumericFeature? Pan = null,
    DiscoveredNumericFeature? Tilt = null,
    DiscoveredNumericFeature? Zoom = null,
    DiscoveredEnumFeature? PtzPreset = null,
    DiscoveredToggleFeature? PtzMoving = null,
    DiscoveredToggleFeature? MicrophoneMuted = null,
    DiscoveredNumericFeature? MicrophoneVolume = null,
    DiscoveredToggleFeature? MicrophoneAgc = null,
    DiscoveredToggleFeature? SpeakerMuted = null,
    DiscoveredNumericFeature? SpeakerVolume = null,
    DiscoveredEnumFeature? TwoWayTalk = null,
    DiscoveredToggleFeature? StatusLight = null,
    DiscoveredEnumFeature? StatusLightBrightness = null,
    DiscoveredToggleFeature? ChimeEnabled = null,
    DiscoveredEnumFeature? ChimeSound = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties)
{
    /// <summary>The light of the camera.</summary>
    public DiscoveredToggleFeature? Light { get; init; }

    /// <summary>The brightness of the light of the camera.</summary>
    public DiscoveredNumericFeature? LightBrightness { get; init; }

    /// <summary>The device events this camera declares it can raise, such as <c>camera.doorbellPressed</c>. Null means the
    /// camera declares none, which is not the same as raising none.</summary>
    public IReadOnlyList<string>? AvailableEventTypes { get; init; }
}

/// <summary>A discovered chime. <c>Command</c> carries the <c>play</c> verb; <c>Sound</c> offers the installed sounds
/// and selects the one that plays; <c>Enabled</c> turns the chime on or off.</summary>
public sealed record DiscoveredChimeDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredEnumFeature Command,
    DiscoveredEnumFeature? Sound = null,
    DiscoveredToggleFeature? Enabled = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties);

/// <summary>A discovered household appliance; all slots optional. <c>OperationalState</c> is the read-only programme
/// state and <c>Command</c> the writable verb set; <c>DeviceClass</c> names which appliance it is.</summary>
public sealed record DiscoveredApplianceDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredEnumFeature? DeviceClass = null,
    DiscoveredEnumFeature? OperationalState = null,
    DiscoveredEnumFeature? Command = null,
    DiscoveredEnumFeature? Mode = null,
    DiscoveredTextFeature? Phase = null,
    DiscoveredNumericFeature? RemainingTime = null,
    DiscoveredTextFeature? Error = null,
    DiscoveredToggleFeature? IsOn = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties)
{
    /// <summary>The compartments or cooking zones of the appliance.</summary>
    public IReadOnlyList<DiscoveredApplianceChannel>? Channels { get; init; }
}

/// <summary>A discovered air purifier. <c>State</c> turns it on and off; the fan members mirror
/// <see cref="DiscoveredFanDevice"/>, the readings mirror <see cref="DiscoveredSensorDevice"/>, and the filter members report the
/// life and the change indication of the HEPA and activated-carbon filters. <c>Command</c> carries the filter reset verbs.</summary>
public sealed record DiscoveredAirPurifierDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredToggleFeature State,
    DiscoveredEnumFeature? FanMode = null,
    DiscoveredToggleFeature? Oscillating = null,
    DiscoveredNumericFeature? SpeedPercent = null,
    DiscoveredEnumFeature? PresetMode = null,
    DiscoveredEnumFeature? Direction = null,
    DiscoveredNumericFeature? Temperature = null,
    DiscoveredNumericFeature? Humidity = null,
    DiscoveredNumericFeature? Co2 = null,
    DiscoveredNumericFeature? Voc = null,
    DiscoveredNumericFeature? Pm1 = null,
    DiscoveredNumericFeature? Pm25 = null,
    DiscoveredNumericFeature? Pm10 = null,
    DiscoveredNumericFeature? Formaldehyde = null,
    DiscoveredNumericFeature? AirQualityIndex = null,
    DiscoveredEnumFeature? AirQuality = null,
    DiscoveredNumericFeature? HepaFilterLife = null,
    DiscoveredNumericFeature? CarbonFilterLife = null,
    DiscoveredEnumFeature? HepaFilterChange = null,
    DiscoveredEnumFeature? CarbonFilterChange = null,
    DiscoveredEnumFeature? Command = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties);

/// <summary>A discovered electric vehicle charger. The device kind makes it a charger; every slot is declared only
/// when the device exposes it, and <c>State</c> reports the charger's state.</summary>
public sealed record DiscoveredEvChargerDevice(
    string SourceId, string FriendlyName, string? SourceTopic,
    DiscoveredEnumFeature? State = null,
    DiscoveredToggleFeature? ChargingEnabled = null,
    DiscoveredNumericFeature? MaximumChargeCurrent = null,
    DiscoveredNumericFeature? CircuitCapacity = null,
    DiscoveredNumericFeature? SessionEnergy = null,
    DiscoveredNumericFeature? SessionDuration = null,
    DiscoveredNumericFeature? Power = null,
    DiscoveredNumericFeature? Energy = null,
    DiscoveredEnumFeature? Mode = null,
    DiscoveredTextFeature? Fault = null,
    DiscoveredNumericFeature? StateOfCharge = null,
    IReadOnlyCollection<DiscoveredUnmappedProperty>? UnmappedProperties = null)
    : TypedDiscoveredDevice(SourceId, FriendlyName, SourceTopic, UnmappedProperties);
