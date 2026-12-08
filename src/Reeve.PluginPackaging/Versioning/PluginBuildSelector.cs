namespace Reeve.PluginPackaging.Versioning;

public enum PluginBuildRefusal
{
    NoBuilds,
    TargetFrameworkUnsupported,
    SdkIncompatible,
}

public abstract record PluginBuildSelection
{
    private PluginBuildSelection() { }

    public sealed record Selected(PluginBuildDeclaration Build, SemVer? UnmetFloor = null) : PluginBuildSelection;

    public sealed record Refused(PluginBuildRefusal Reason, int? RequiredRuntimeMajor, SemVer? RequiredSdkVersion, SdkCompatibilityVerdict? Verdict = null) : PluginBuildSelection;
}

public static class PluginBuildSelector
{
    public static PluginBuildSelection Select(
        IReadOnlyList<PluginBuildDeclaration> builds, int runtimeMajor, SemVer sdkVersion, bool warnOnFloor)
    {
        SdkCompatibility.RequireProvided(sdkVersion);
        if (builds.Count == 0)
            return new PluginBuildSelection.Refused(PluginBuildRefusal.NoBuilds, null, null);

        if (builds.All(build => build.SdkFloor is null))
            return new PluginBuildSelection.Refused(
                PluginBuildRefusal.SdkIncompatible, null, null, SdkCompatibility.Judge(sdkVersion, (SemVer?)null));

        var candidates = builds.Where(build => build.FrameworkMajor is not { } major || major <= runtimeMajor).ToList();
        if (candidates.Count == 0)
            return new PluginBuildSelection.Refused(
                PluginBuildRefusal.TargetFrameworkUnsupported, builds.Min(build => build.FrameworkMajor), null);

        var judged = candidates
            .Select(build => (Build: build, Verdict: SdkCompatibility.JudgeBuild(sdkVersion, build)))
            .ToList();

        var meeting = judged.Where(entry => entry.Verdict.IsCompatible).Select(entry => entry.Build).ToList();
        if (meeting.Count > 0)
            return new PluginBuildSelection.Selected(Highest(meeting));

        if (warnOnFloor)
        {
            var warnable = judged.Where(entry => entry.Verdict.IsWarnable).Select(entry => entry.Build).ToList();
            if (warnable.Count > 0)
            {
                var highest = Highest(warnable);
                return new PluginBuildSelection.Selected(highest, highest.SdkFloor);
            }
        }

        var refusal = judged
            .OrderBy(entry => entry.Verdict.Outcome)
            .ThenBy(entry => entry.Build.SdkFloor)
            .First();
        return new PluginBuildSelection.Refused(
            PluginBuildRefusal.SdkIncompatible, null, refusal.Build.SdkFloor, refusal.Verdict);
    }

    private static PluginBuildDeclaration Highest(IReadOnlyList<PluginBuildDeclaration> builds) =>
        builds.OrderByDescending(build => build.FrameworkMajor ?? 0).First();
}
