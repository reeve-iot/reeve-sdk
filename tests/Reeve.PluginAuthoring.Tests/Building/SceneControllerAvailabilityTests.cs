using AwesomeAssertions;
using Reeve.Contracts.Devices.Canonical;
using Reeve.PluginAbstractions;
using Reeve.PluginAuthoring.Building;

namespace Reeve.PluginAuthoring.Tests.Building;

public sealed class SceneControllerAvailabilityTests
{
    private const string Key = "scenecontroller.lastUsedDial";

    [Fact]
    public void A_declared_last_used_dial_keeps_its_range_and_takes_the_label_of_the_catalog()
    {
        var declared = Declare(new DiscoveredNumericFeature("dial", "Dial", false, 1, 3, 1));

        declared.Kind.Should().Be(CapabilityKind.Number);
        declared.Controllable.Should().BeFalse();
        declared.Label.Should().Be("Last used dial");
        (declared.Min, declared.Max, declared.Step, declared.Unit).Should().Be((1d, 3d, 1d, CanonicalUnits.Index));
    }

    [Fact]
    public void A_range_that_starts_below_the_first_dial_is_dropped()
    {
        var declared = Declare(new DiscoveredNumericFeature("dial", "Dial", false, 0, 2, 1));

        (declared.Min, declared.Max, declared.Step).Should().Be((null, null, null));
    }

    private static CapabilityAvailability Declare(DiscoveredNumericFeature dial) =>
        CanonicalAvailability.For(DeviceType.SceneController)
            .Number(Key, dial.IsControllable, dial.MinValue, dial.MaxValue, dial.Step)
            .Build()
            .Capabilities.Single();
}
