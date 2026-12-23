namespace Reeve.PluginPackaging.Versioning;

public enum PluginBuildRefusal
{
    NoBuilds,
    TargetFrameworkUnsupported,
    SdkIncompatible,
    RuntimeIdentifierUnsupported,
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
        IReadOnlyList<PluginBuildDeclaration> builds, int runtimeMajor, SemVer sdkVersion, bool warnOnFloor) =>
        Select(builds, runtimeMajor, PluginRuntimeIdentifiers.Current, sdkVersion, warnOnFloor);

    /// <summary>Selects the build of a plugin that a host runs.</summary>
    /// <param name="builds">The builds of the manifest.</param>
    /// <param name="runtimeMajor">The major version of the .NET runtime of the host.</param>
    /// <param name="runtimeIdentifier">The runtime identifier of the host, or <see langword="null"/> when it runs no native plugin.</param>
    /// <param name="sdkVersion">The SDK version the host provides.</param>
    /// <param name="warnOnFloor">Whether a build whose floor is above <paramref name="sdkVersion"/> may be selected.</param>
    public static PluginBuildSelection Select(
        IReadOnlyList<PluginBuildDeclaration> builds, int runtimeMajor, string? runtimeIdentifier, SemVer sdkVersion, bool warnOnFloor)
    {
        SdkCompatibility.RequireProvided(sdkVersion);
        if (builds.Count == 0)
            return new PluginBuildSelection.Refused(PluginBuildRefusal.NoBuilds, null, null);

        if (builds.All(build => build.SdkFloor is null))
            return new PluginBuildSelection.Refused(
                PluginBuildRefusal.SdkIncompatible, null, null, SdkCompatibility.Judge(sdkVersion, (SemVer?)null));

        var candidates = builds.Where(build => build.RuntimeIdentifier is { } runtime
            ? runtime == runtimeIdentifier
            : build.FrameworkMajor is not { } major || major <= runtimeMajor).ToList();
        if (candidates.Count == 0 && builds.Any(build => build.RuntimeIdentifier is not null))
            return new PluginBuildSelection.Refused(PluginBuildRefusal.RuntimeIdentifierUnsupported, null, null);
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
