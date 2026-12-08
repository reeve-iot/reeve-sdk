using AwesomeAssertions;
using Xunit;

namespace Reeve.PluginPackaging.Tests;

public sealed class SdkCompatibilityTests
{
    private static SemVer V(string version) =>
        SemVer.TryParse(version, out var parsed) ? parsed : throw new ArgumentException(version);

    [Theory]
    [InlineData("1.4.0", "1.4.0")]
    [InlineData("1.4.1", "1.4.0")]
    [InlineData("1.5.0", "1.4.0")]
    [InlineData("1.10.0", "1.4.7")]
    [InlineData("2.0.0", "2.0.0")]
    [InlineData("1.4.0-rc.1", "1.4.0-rc.1")]
    [InlineData("1.4.0", "1.4.0-rc.1")]
    public void A_host_in_the_floors_major_at_or_above_it_runs_the_plugin(string provided, string floor)
    {
        var verdict = SdkCompatibility.Judge(V(provided), V(floor));

        verdict.IsCompatible.Should().BeTrue();
        verdict.Outcome.Should().Be(SdkCompatibilityOutcome.Compatible);
        verdict.ReasonCode.Should().BeNull();
        verdict.Message.Should().BeNull();
        verdict.IsWarnable.Should().BeFalse();
    }

    [Theory]
    [InlineData("1.3.9", "1.4.0")]
    [InlineData("1.4.0", "1.4.1")]
    [InlineData("1.4.0-rc.1", "1.4.0")]
    public void A_host_below_the_floor_in_the_same_major_is_too_old(string provided, string floor)
    {
        var verdict = SdkCompatibility.Judge(V(provided), V(floor));

        verdict.IsCompatible.Should().BeFalse();
        verdict.Outcome.Should().Be(SdkCompatibilityOutcome.TooOld);
        verdict.ReasonCode.Should().Be("sdk_too_old");
        verdict.Message.Should().Be(
            $"This plugin needs Reeve SDK {floor} or newer in the 1.x line; this Reeve provides SDK {provided}. "
            + $"Upgrade Reeve to a release that provides SDK {floor}.");
    }

    [Fact]
    public void Only_a_too_old_host_is_warnable()
    {
        SdkCompatibility.Judge(V("1.3.0"), V("1.4.0")).IsWarnable.Should().BeTrue();
        SdkCompatibility.Judge(V("2.0.0"), V("1.4.0")).IsWarnable.Should().BeFalse();
        SdkCompatibility.Judge(V("1.4.0"), V("2.0.0")).IsWarnable.Should().BeFalse();
        SdkCompatibility.Judge(V("1.4.0"), (SemVer?)null).IsWarnable.Should().BeFalse();
    }

    [Fact]
    public void A_host_in_a_newer_major_than_the_plugin_asks_for_a_plugin_release_built_for_it()
    {
        var verdict = SdkCompatibility.Judge(V("2.1.0"), V("1.4.0"));

        verdict.IsCompatible.Should().BeFalse();
        verdict.Outcome.Should().Be(SdkCompatibilityOutcome.MajorMismatch);
        verdict.ReasonCode.Should().Be("sdk_major_mismatch");
        verdict.Message.Should().Be(
            "This plugin was built for Reeve SDK 1.x; this Reeve provides SDK 2.x. "
            + "Install a release of the plugin built for SDK 2.x.");
    }

    [Fact]
    public void A_host_in_an_older_major_than_the_plugin_asks_to_upgrade_reeve()
    {
        var verdict = SdkCompatibility.Judge(V("1.9.0"), V("2.0.0"));

        verdict.IsCompatible.Should().BeFalse();
        verdict.Outcome.Should().Be(SdkCompatibilityOutcome.MajorMismatch);
        verdict.ReasonCode.Should().Be("sdk_major_mismatch");
        verdict.Message.Should().Be(
            "This plugin was built for Reeve SDK 2.x; this Reeve provides SDK 1.x. "
            + "Upgrade Reeve to a release that provides SDK 2.x.");
    }

    [Fact]
    public void A_different_major_is_a_mismatch_even_when_the_host_version_is_numerically_lower_or_higher()
    {
        SdkCompatibility.Judge(V("1.0.0"), V("3.0.0")).Outcome.Should().Be(SdkCompatibilityOutcome.MajorMismatch);
        SdkCompatibility.Judge(V("3.0.0"), V("1.0.0")).Outcome.Should().Be(SdkCompatibilityOutcome.MajorMismatch);
    }

    [Fact]
    public void A_build_without_a_floor_is_refused_as_built_before_the_split_and_names_the_release_to_rebuild_against()
    {
        var verdict = SdkCompatibility.Judge(V("1.4.2"), (SemVer?)null);

        verdict.IsCompatible.Should().BeFalse();
        verdict.Outcome.Should().Be(SdkCompatibilityOutcome.FloorMissing);
        verdict.ReasonCode.Should().Be("sdk_floor_missing");
        verdict.Message.Should().Be(
            "This plugin was built before the Reeve SDK split or declares no minSdkVersion. "
            + "Rebuild it against Reeve SDK 1.4.2, the release this Reeve provides.");
    }

    [Fact]
    public void A_build_declaration_is_judged_by_its_floor()
    {
        var build = new PluginBuildDeclaration("net11.0", new string('a', 64), null, V("1.5.0"));
        var floorless = build with { SdkFloor = null };

        SdkCompatibility.JudgeBuild(V("1.5.0"), build).IsCompatible.Should().BeTrue();
        SdkCompatibility.JudgeBuild(V("1.4.0"), build).Outcome.Should().Be(SdkCompatibilityOutcome.TooOld);
        SdkCompatibility.JudgeBuild(V("1.5.0"), floorless).Outcome.Should().Be(SdkCompatibilityOutcome.FloorMissing);
    }

    [Theory]
    [InlineData("1.3.0", "1.4.0", true)]
    [InlineData("1.9.0", "2.0.0", true)]
    [InlineData("2.1.0", "1.4.0", false)]
    [InlineData("1.4.0", "1.4.0", false)]
    public void The_verdict_says_whether_upgrading_reeve_cures_it(string provided, string floor, bool cures)
    {
        SdkCompatibility.Judge(V(provided), V(floor)).UpgradingReeveCures.Should().Be(cures);
    }

    [Fact]
    public void A_missing_floor_is_not_cured_by_upgrading_reeve()
    {
        SdkCompatibility.Judge(V("1.4.0"), (SemVer?)null).UpgradingReeveCures.Should().BeFalse();
    }

    [Theory]
    [InlineData("1.5.0", "1.5.0")]
    [InlineData("1.6.2", "1.5.0")]
    public void A_floor_at_or_above_the_compiled_version_in_its_major_is_within_bounds(string floor, string builtAgainst)
    {
        SdkCompatibility.JudgeFloorBound(V(floor), V(builtAgainst)).IsCompatible.Should().BeTrue();
    }

    [Theory]
    [InlineData("1.4.0", "1.5.0")]
    [InlineData("2.0.0", "1.5.0")]
    [InlineData("1.9.0", "2.0.0")]
    public void A_floor_below_the_compiled_version_or_in_another_major_is_refused_with_its_own_code(string floor, string builtAgainst)
    {
        var verdict = SdkCompatibility.JudgeFloorBound(V(floor), V(builtAgainst));

        verdict.IsCompatible.Should().BeFalse();
        verdict.Outcome.Should().Be(SdkCompatibilityOutcome.FloorBelowBuild);
        verdict.ReasonCode.Should().Be("sdk_floor_below_build");
        verdict.IsWarnable.Should().BeFalse();
        verdict.Message.Should().Contain(floor).And.Contain(builtAgainst);
    }

    [Fact]
    public void A_default_provided_version_is_an_argument_error_not_a_verdict()
    {
        var judge = () => SdkCompatibility.Judge(default, V("1.4.0"));
        var select = () => Reeve.PluginPackaging.Versioning.PluginBuildSelector.Select([], 11, default, warnOnFloor: false);

        judge.Should().Throw<ArgumentException>().WithParameterName("provided");
        select.Should().Throw<ArgumentException>().WithParameterName("provided");
    }

    [Theory]
    [InlineData("""{"libraries":{"Reeve.PluginAbstractions/1.5.2":{"type":"package"},"Other/9.0.0":{}}}""", "1.5.2")]
    [InlineData("""{"libraries":{"reeve.pluginabstractions/1.4.0-rc.1":{}}}""", "1.4.0-rc.1")]
    public void The_compiled_version_is_read_from_the_deps_libraries(string deps, string expected)
    {
        using var document = System.Text.Json.JsonDocument.Parse(deps);

        SdkCompatibility.BuiltAgainst(document.RootElement).Should().Be(V(expected));
    }

    [Theory]
    [InlineData("""{"libraries":{"Other/9.0.0":{}}}""")]
    [InlineData("""{"libraries":{"Reeve.PluginAbstractions/not-a-version":{}}}""")]
    [InlineData("""{"targets":{}}""")]
    [InlineData("""[]""")]
    public void A_deps_file_that_names_no_usable_sdk_version_reads_as_none(string deps)
    {
        using var document = System.Text.Json.JsonDocument.Parse(deps);

        SdkCompatibility.BuiltAgainst(document.RootElement).Should().BeNull();
    }
}
