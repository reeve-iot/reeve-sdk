using AwesomeAssertions;
using Reeve.PluginPackaging.Versioning;
using Xunit;

namespace Reeve.PluginPackaging.Tests.Versioning;

public sealed class PluginBuildSelectorTests
{
    private static PluginBuildDeclaration Build(string framework, string? floor) =>
        new(framework, new string('a', 64), null, floor is null ? null : V(floor));

    private static SemVer V(string version) => SemVer.TryParse(version, out var parsed) ? parsed : throw new ArgumentException(version);

    private static string? Chosen(PluginBuildSelection selection) =>
        (selection as PluginBuildSelection.Selected)?.Build.TargetFramework;

    [Fact]
    public void Row_1_a_net10_build_loads_on_a_net10_host()
    {
        var selection = PluginBuildSelector.Select([Build("net10.0", "1.2.0")], 10, V("1.3.0"), warnOnFloor: false);

        Chosen(selection).Should().Be("net10.0");
    }

    [Fact]
    public void Row_2_a_net10_host_loads_net10_when_net11_is_also_offered()
    {
        var selection = PluginBuildSelector.Select(
            [Build("net10.0", "1.2.0"), Build("net11.0", "1.6.0")], 10, V("1.9.0"), warnOnFloor: false);

        Chosen(selection).Should().Be("net10.0");
    }

    [Fact]
    public void Row_3_a_net11_host_that_meets_the_net11_floor_loads_net11()
    {
        var selection = PluginBuildSelector.Select(
            [Build("net10.0", "1.2.0"), Build("net11.0", "1.6.0")], 11, V("1.6.0"), warnOnFloor: false);

        Chosen(selection).Should().Be("net11.0");
    }

    [Fact]
    public void Row_4_a_net11_host_below_the_net11_floor_loads_net10()
    {
        var selection = PluginBuildSelector.Select(
            [Build("net10.0", "1.2.0"), Build("net11.0", "1.6.0")], 11, V("1.5.0"), warnOnFloor: false);

        Chosen(selection).Should().Be("net10.0");
    }

    [Fact]
    public void Row_5_a_net12_host_that_meets_both_floors_loads_the_highest_available_framework()
    {
        var selection = PluginBuildSelector.Select(
            [Build("net10.0", "1.2.0"), Build("net11.0", "1.6.0")], 12, V("1.9.0"), warnOnFloor: false);

        Chosen(selection).Should().Be("net11.0");
    }

    [Fact]
    public void Row_6_a_net10_host_refuses_a_release_that_only_has_net11()
    {
        var selection = PluginBuildSelector.Select([Build("net11.0", "1.6.0")], 10, V("1.9.0"), warnOnFloor: false);

        selection.Should().BeEquivalentTo(new PluginBuildSelection.Refused(
            PluginBuildRefusal.TargetFrameworkUnsupported, 11, null, null));
    }

    [Fact]
    public void Row_7_a_net10_host_below_the_only_floor_is_refused_naming_the_floor()
    {
        var selection = PluginBuildSelector.Select([Build("net10.0", "1.2.0")], 10, V("1.1.0"), warnOnFloor: false);

        selection.Should().BeEquivalentTo(new PluginBuildSelection.Refused(
            PluginBuildRefusal.SdkIncompatible, null, V("1.2.0"), SdkCompatibility.Judge(V("1.1.0"), V("1.2.0"))));
    }

    [Fact]
    public void The_framework_refusal_names_the_lowest_framework_the_release_offers()
    {
        var selection = PluginBuildSelector.Select(
            [Build("net12.0", "1.0.0"), Build("net11.0", "1.0.0")], 10, V("1.9.0"), warnOnFloor: false);

        selection.Should().BeEquivalentTo(new PluginBuildSelection.Refused(
            PluginBuildRefusal.TargetFrameworkUnsupported, 11, null, null));
    }

    [Fact]
    public void The_floor_refusal_names_the_lowest_floor_among_the_candidates_not_among_all_builds()
    {
        var selection = PluginBuildSelector.Select(
            [Build("net10.0", "1.4.0"), Build("net11.0", "1.2.0")], 10, V("1.0.0"), warnOnFloor: false);

        selection.Should().BeEquivalentTo(new PluginBuildSelection.Refused(
            PluginBuildRefusal.SdkIncompatible, null, V("1.4.0"), SdkCompatibility.Judge(V("1.0.0"), V("1.4.0"))));
    }

    [Fact]
    public void With_several_candidates_the_floor_refusal_names_the_lowest_floor_among_them()
    {
        var selection = PluginBuildSelector.Select(
            [Build("net10.0", "1.4.0"), Build("net11.0", "1.6.0")], 11, V("1.0.0"), warnOnFloor: false);

        selection.Should().BeEquivalentTo(new PluginBuildSelection.Refused(
            PluginBuildRefusal.SdkIncompatible, null, V("1.4.0"), SdkCompatibility.Judge(V("1.0.0"), V("1.4.0"))));
    }

    [Fact]
    public void Frameworks_compare_as_numbers_so_net100_ranks_above_net99()
    {
        var selection = PluginBuildSelector.Select(
            [Build("net99.0", "1.0.0"), Build("net100.0", "1.0.0"), Build("net9.0", "1.0.0")], 120, V("1.0.0"), warnOnFloor: false);

        Chosen(selection).Should().Be("net100.0");
    }

    [Fact]
    public void The_order_in_which_builds_are_declared_does_not_change_the_choice()
    {
        var builds = new[] { Build("net10.0", "1.0.0"), Build("net11.0", "1.0.0"), Build("net12.0", "1.0.0") };

        foreach (var order in new[] { builds, builds.Reverse().ToArray(), new[] { builds[1], builds[2], builds[0] } })
            Chosen(PluginBuildSelector.Select(order, 12, V("1.9.0"), warnOnFloor: false)).Should().Be("net12.0");
    }

    [Fact]
    public void Warn_mode_loads_the_highest_candidate_with_a_warning_when_no_build_meets_its_floor()
    {
        var selection = PluginBuildSelector.Select(
            [Build("net10.0", "1.4.0"), Build("net11.0", "1.6.0")], 11, V("1.0.0"), warnOnFloor: true);

        selection.Should().BeOfType<PluginBuildSelection.Selected>()
            .Which.Should().Match<PluginBuildSelection.Selected>(s =>
                s.Build.TargetFramework == "net11.0" && s.UnmetFloor == V("1.6.0"));
    }

    [Fact]
    public void Warn_mode_still_prefers_a_build_that_meets_its_floor()
    {
        var selection = PluginBuildSelector.Select(
            [Build("net10.0", "1.0.0"), Build("net11.0", "1.6.0")], 11, V("1.2.0"), warnOnFloor: true);

        selection.Should().BeOfType<PluginBuildSelection.Selected>()
            .Which.Should().Match<PluginBuildSelection.Selected>(s => s.Build.TargetFramework == "net10.0" && s.UnmetFloor == null);
    }

    [Fact]
    public void Warn_mode_does_not_reach_the_framework_refusal()
    {
        var selection = PluginBuildSelector.Select([Build("net11.0", "1.6.0")], 10, V("1.0.0"), warnOnFloor: true);

        selection.Should().BeOfType<PluginBuildSelection.Refused>()
            .Which.Reason.Should().Be(PluginBuildRefusal.TargetFrameworkUnsupported);
    }

    [Fact]
    public void A_build_without_a_floor_is_refused_as_floor_missing_whatever_the_host()
    {
        var selection = PluginBuildSelector.Select([Build("net10.0", null)], 10, V("1.9.0"), warnOnFloor: false);

        selection.Should().BeEquivalentTo(new PluginBuildSelection.Refused(
            PluginBuildRefusal.SdkIncompatible, null, null, SdkCompatibility.Judge(V("1.9.0"), (SemVer?)null)));
    }

    [Fact]
    public void Warn_mode_never_loads_a_build_without_a_floor()
    {
        var selection = PluginBuildSelector.Select([Build("net10.0", null)], 10, V("1.9.0"), warnOnFloor: true);

        selection.Should().BeOfType<PluginBuildSelection.Refused>()
            .Which.Verdict!.Outcome.Should().Be(SdkCompatibilityOutcome.FloorMissing);
    }

    [Fact]
    public void Warn_mode_never_loads_a_build_for_another_major()
    {
        var selection = PluginBuildSelector.Select([Build("net10.0", "2.0.0")], 10, V("1.9.0"), warnOnFloor: true);

        selection.Should().BeOfType<PluginBuildSelection.Refused>()
            .Which.Verdict!.Outcome.Should().Be(SdkCompatibilityOutcome.MajorMismatch);
    }

    [Fact]
    public void A_host_in_another_major_refuses_even_a_floor_it_numerically_exceeds()
    {
        var selection = PluginBuildSelector.Select([Build("net10.0", "1.0.0")], 10, V("2.0.0"), warnOnFloor: false);

        selection.Should().BeOfType<PluginBuildSelection.Refused>()
            .Which.Verdict!.ReasonCode.Should().Be("sdk_major_mismatch");
    }

    [Fact]
    public void A_floor_refusal_prefers_the_too_old_verdict_that_upgrading_reeve_would_fix()
    {
        var selection = PluginBuildSelector.Select(
            [Build("net10.0", "2.0.0"), Build("net11.0", "1.9.0")], 11, V("1.5.0"), warnOnFloor: false);

        selection.Should().BeOfType<PluginBuildSelection.Refused>()
            .Which.Should().Match<PluginBuildSelection.Refused>(r =>
                r.Verdict!.ReasonCode == "sdk_too_old" && r.RequiredSdkVersion == V("1.9.0"));
    }

    [Fact]
    public void A_flat_build_has_no_declared_framework_and_is_judged_by_its_floor_like_any_other()
    {
        var flat = new PluginBuildDeclaration(null, null, null, V("1.9.0"));

        PluginBuildSelector.Select([flat], 10, V("1.9.0"), warnOnFloor: false).Should().BeOfType<PluginBuildSelection.Selected>();
        PluginBuildSelector.Select([flat], 10, V("1.8.0"), warnOnFloor: false).Should().BeOfType<PluginBuildSelection.Refused>();
    }

    [Fact]
    public void A_release_of_floorless_builds_is_refused_as_floor_missing_before_the_framework_is_considered()
    {
        var selection = PluginBuildSelector.Select([Build("net12.0", null)], 11, V("1.9.0"), warnOnFloor: false);

        selection.Should().BeOfType<PluginBuildSelection.Refused>().Which.Should().Match<PluginBuildSelection.Refused>(r =>
            r.Reason == PluginBuildRefusal.SdkIncompatible && r.Verdict!.ReasonCode == "sdk_floor_missing");
    }

    [Fact]
    public void A_refusal_says_whether_upgrading_reeve_cures_it()
    {
        PluginBuildSelector.Select([Build("net10.0", "1.9.0")], 10, V("1.5.0"), warnOnFloor: false)
            .Should().BeOfType<PluginBuildSelection.Refused>().Which.Verdict!.UpgradingReeveCures.Should().BeTrue();
        PluginBuildSelector.Select([Build("net10.0", "1.0.0")], 10, V("2.0.0"), warnOnFloor: false)
            .Should().BeOfType<PluginBuildSelection.Refused>().Which.Verdict!.UpgradingReeveCures.Should().BeFalse();
    }

    [Fact]
    public void No_builds_at_all_is_an_invalid_manifest()
    {
        PluginBuildSelector.Select([], 10, V("1.0.0"), warnOnFloor: false).Should()
            .BeEquivalentTo(new PluginBuildSelection.Refused(PluginBuildRefusal.NoBuilds, null, null, null));
    }

    private static PluginBuildDeclaration Native(string runtimeIdentifier, string? floor = "1.14.0") =>
        new(null, new string('a', 64), null, floor is null ? null : V(floor)) { RuntimeIdentifier = runtimeIdentifier };

    [Theory]
    [InlineData("linux-x64")]
    [InlineData("linux-arm64")]
    public void A_host_runs_the_native_build_of_its_own_platform(string host)
    {
        var selection = PluginBuildSelector.Select(
            [Native("linux-x64"), Native("linux-arm64")], 11, host, V("1.14.0"), warnOnFloor: false);

        selection.Should().BeOfType<PluginBuildSelection.Selected>().Which.Build.RuntimeIdentifier.Should().Be(host);
    }

    [Theory]
    [InlineData("linux-arm64")]
    [InlineData(null)]
    public void A_native_plugin_without_a_build_for_the_host_is_refused_for_its_platform(string? host)
    {
        var selection = PluginBuildSelector.Select([Native("linux-x64")], 11, host, V("1.14.0"), warnOnFloor: true);

        selection.Should().BeOfType<PluginBuildSelection.Refused>()
            .Which.Reason.Should().Be(PluginBuildRefusal.RuntimeIdentifierUnsupported);
    }

    [Fact]
    public void The_floor_of_a_native_build_is_judged_like_that_of_a_framework_build()
    {
        PluginBuildSelection Select(bool warn) =>
            PluginBuildSelector.Select([Native("linux-x64", "1.15.0")], 11, "linux-x64", V("1.14.0"), warn);

        Select(warn: false).Should().BeOfType<PluginBuildSelection.Refused>().Which.Reason.Should().Be(PluginBuildRefusal.SdkIncompatible);
        Select(warn: true).Should().BeOfType<PluginBuildSelection.Selected>().Which.UnmetFloor.Should().Be(V("1.15.0"));
    }

    [Fact]
    public void Without_a_named_platform_the_native_build_of_this_process_is_selected()
    {
        var selection = PluginBuildSelector.Select(
            [Native("linux-x64"), Native("linux-arm64")], 11, V("1.14.0"), warnOnFloor: false);

        selection.Should().BeOfType<PluginBuildSelection.Selected>()
            .Which.Build.RuntimeIdentifier.Should().Be(PluginRuntimeIdentifiers.Current);
    }
}
