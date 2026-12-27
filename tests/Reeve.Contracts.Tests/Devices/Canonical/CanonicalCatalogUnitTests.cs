using AwesomeAssertions;
using Reeve.Contracts.Devices.Canonical;
using Reeve.Contracts.Devices.Canonical.Generated;

namespace Reeve.Contracts.Tests.Devices.Canonical;

public sealed class CanonicalCatalogUnitTests
{
    [Fact]
    public void Every_number_of_the_catalog_has_a_unit()
    {
        var withoutUnit = CanonicalCapabilityCatalog.All.Values
            .Concat(CanonicalCapabilityCatalog.ChannelMembers.Values)
            .SelectMany(entries => entries)
            .Where(entry => entry.Kind == CapabilityKind.Number && string.IsNullOrWhiteSpace(entry.Unit))
            .Select(entry => entry.Key);

        withoutUnit.Should().BeEmpty();
    }
}
