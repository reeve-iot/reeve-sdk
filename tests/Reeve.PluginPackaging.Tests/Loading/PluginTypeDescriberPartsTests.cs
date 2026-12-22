using AwesomeAssertions;
using Reeve.PluginAbstractions;
using Reeve.PluginPackaging.Loading;
using Reeve.PluginPackaging.Declarations;
using Reeve.Tests.Shared;
using Xunit;

namespace Reeve.PluginPackaging.Tests.Loading;

[Collection(PoolBlockMarksCollection.Name)]
public sealed class PluginTypeDescriberPartsTests
{
    private static PluginTypeDescriptor Describe(string fixture, string pluginTypeId) =>
        new PluginTypeDescriber().Describe(PoolFixtureAssemblies.PathOf(fixture), pluginTypeId);

    [Fact]
    public void The_subscriber_classes_of_an_assembly_are_listed_by_full_name_and_not_constructed()
    {
        var log = Path.Combine(Path.GetTempPath(), "pool-subscriber-" + Guid.NewGuid().ToString("N") + ".log");
        try
        {
            using var mark = new EnvironmentMark("POOL_SUBSCRIBER_CONSTRUCTION_LOG", log);

            var subscribers = Describe("PluginForPool", "pool-fixture").Parts.AlertSubscribers;

            subscribers.Select(subscriber => subscriber.TypeName).Should().Contain("PluginForPool.PoolRecordingAlertSubscriber");
            File.Exists(log).Should().BeFalse("describing lists the class and never constructs it");
        }
        finally
        {
            File.Delete(log);
        }
    }

    [Fact]
    public void An_abstract_subscriber_class_is_not_listed()
    {
        var subscribers = Describe("PluginForPool", "pool-fixture").Parts.AlertSubscribers;

        subscribers.Select(subscriber => subscriber.TypeName).Should().NotContain("PluginForPool.PoolAbstractAlertSubscriber");
    }

    [Fact]
    public void An_assembly_without_subscribers_has_an_empty_list()
    {
        var parts = Describe("PluginWithBareFactory", "bare-factory").Parts;

        parts.AlertSubscribers.Should().BeEmpty();
    }
}
