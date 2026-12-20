using AwesomeAssertions;
using Reeve.Contracts.Devices.Canonical;

namespace Reeve.Contracts.Tests.Devices.Canonical;

public sealed class DeviceTypeOrdinalsTests
{
    [Fact]
    public void The_type_set_is_append_only_so_ordinals_already_stored_keep_decoding()
    {
        var byOrdinal = Enum.GetValues<DeviceType>().ToDictionary(type => (int)type, type => type.ToString());

        byOrdinal.Should().Equal(new Dictionary<int, string>
        {
            [0] = nameof(DeviceType.Switch),
            [1] = nameof(DeviceType.Light),
            [2] = nameof(DeviceType.Outlet),
            [3] = nameof(DeviceType.Sensor),
            [4] = nameof(DeviceType.Climate),
            [5] = nameof(DeviceType.Cover),
            [6] = nameof(DeviceType.Lock),
            [7] = nameof(DeviceType.Fan),
            [8] = nameof(DeviceType.SmokeCoDetector),
            [9] = nameof(DeviceType.GasDetector),
            [10] = nameof(DeviceType.Valve),
            [11] = nameof(DeviceType.Coordinator),
            [12] = nameof(DeviceType.Siren),
            [13] = nameof(DeviceType.Humidifier),
            [14] = nameof(DeviceType.WaterHeater),
            [15] = nameof(DeviceType.Vacuum),
            [16] = nameof(DeviceType.SceneController),
            [17] = nameof(DeviceType.MediaPlayer),
            [18] = nameof(DeviceType.AlarmControlPanel),
            [19] = nameof(DeviceType.Unknown),
            [20] = nameof(DeviceType.Camera),
            [21] = nameof(DeviceType.Chime),
            [22] = nameof(DeviceType.Appliance),
            [23] = nameof(DeviceType.AirPurifier),
            [24] = nameof(DeviceType.EvCharger),
        });
    }
}
