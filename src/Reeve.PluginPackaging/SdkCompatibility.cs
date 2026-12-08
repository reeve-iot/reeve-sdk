using System.Text.Json;

namespace Reeve.PluginPackaging;

/// <summary>The result of comparing a plugin build's SDK floor with the SDK a host provides.</summary>
public enum SdkCompatibilityOutcome
{
    /// <summary>The host provides the floor's major version at or above the floor.</summary>
    Compatible,

    /// <summary>The host is in the floor's major version but below the floor.</summary>
    TooOld,

    /// <summary>The host and the floor are in different major versions.</summary>
    MajorMismatch,

    /// <summary>The build declares no <c>minSdkVersion</c>; it was built before the SDK split.</summary>
    FloorMissing,

    /// <summary>The floor is below the SDK version the build was compiled against, or in another major version.</summary>
    FloorBelowBuild,
}

/// <summary>
/// A judgement of one build against one provided SDK version: the outcome, the reason code and the message to show.
/// </summary>
/// <param name="Outcome">What the judgement found.</param>
/// <param name="ReasonCode">
/// <c>sdk_too_old</c>, <c>sdk_major_mismatch</c> or <c>sdk_floor_missing</c>; <see langword="null"/> when compatible.
/// </param>
/// <param name="Message">The refusal text with the versions filled in; <see langword="null"/> when compatible.</param>
public sealed record SdkCompatibilityVerdict(SdkCompatibilityOutcome Outcome, string? ReasonCode, string? Message)
{
    /// <summary>Whether the build may run on the provided SDK.</summary>
    public bool IsCompatible => Outcome == SdkCompatibilityOutcome.Compatible;

    /// <summary>
    /// Whether a host configured to warn may still load the build: only <see cref="SdkCompatibilityOutcome.TooOld"/>.
    /// A major mismatch and a missing floor are always refused.
    /// </summary>
    public bool IsWarnable => Outcome == SdkCompatibilityOutcome.TooOld;

    /// <summary>
    /// Whether upgrading Reeve resolves the refusal: a host below the floor, or a host in an older major version than
    /// the floor. A host in a newer major version, a missing floor and a floor below the build are not resolved by it.
    /// </summary>
    public bool UpgradingReeveCures { get; init; }
}

/// <summary>
/// The rule that decides whether a plugin build runs on a host: the floor's major version equals the provided
/// major version and the provided version is at or above the floor. A host calls it at install and at load.
/// </summary>
public static class SdkCompatibility
{
    /// <summary>The reason code for a host below the floor in the floor's major version.</summary>
    public const string TooOldCode = "sdk_too_old";

    /// <summary>The reason code for a host in another major version than the floor.</summary>
    public const string MajorMismatchCode = "sdk_major_mismatch";

    /// <summary>The reason code for a build that declares no <c>minSdkVersion</c>.</summary>
    public const string FloorMissingCode = "sdk_floor_missing";

    /// <summary>The reason code for a floor below the SDK version the build was compiled against.</summary>
    public const string FloorBelowBuildCode = "sdk_floor_below_build";

    /// <summary>Judges a floor against the SDK version a host provides.</summary>
    /// <param name="provided">The version of the SDK the host provides.</param>
    /// <param name="floor">The build's <c>minSdkVersion</c>, or <see langword="null"/> when it declares none.</param>
    /// <exception cref="ArgumentException">The provided version is <c>default(SemVer)</c>, which is a caller bug and not a plugin verdict.</exception>
    public static SdkCompatibilityVerdict Judge(SemVer provided, SemVer? floor)
    {
        RequireProvided(provided);
        if (floor is not { } required)
        {
            return new SdkCompatibilityVerdict(
                SdkCompatibilityOutcome.FloorMissing,
                FloorMissingCode,
                $"This plugin was built before the Reeve SDK split or declares no minSdkVersion. "
                + $"Rebuild it against Reeve SDK {provided}, the release this Reeve provides.");
        }

        if (provided.Major != required.Major)
        {
            var message = required.Major > provided.Major
                ? $"This plugin was built for Reeve SDK {required.Major}.x; this Reeve provides SDK {provided.Major}.x. "
                    + $"Upgrade Reeve to a release that provides SDK {required.Major}.x."
                : $"This plugin was built for Reeve SDK {required.Major}.x; this Reeve provides SDK {provided.Major}.x. "
                    + $"Install a release of the plugin built for SDK {provided.Major}.x.";
            return new SdkCompatibilityVerdict(SdkCompatibilityOutcome.MajorMismatch, MajorMismatchCode, message)
            {
                UpgradingReeveCures = required.Major > provided.Major,
            };
        }

        if (provided < required)
        {
            return new SdkCompatibilityVerdict(
                SdkCompatibilityOutcome.TooOld,
                TooOldCode,
                $"This plugin needs Reeve SDK {required} or newer in the {required.Major}.x line; "
                + $"this Reeve provides SDK {provided}. Upgrade Reeve to a release that provides SDK {required}.")
            {
                UpgradingReeveCures = true,
            };
        }

        return new SdkCompatibilityVerdict(SdkCompatibilityOutcome.Compatible, null, null);
    }

    /// <summary>
    /// Checks a build's floor against the version of <c>Reeve.PluginAbstractions</c> its signed <c>deps.json</c> names:
    /// the floor must be in the same major version and at or above it. A host calls it after it verified the signature.
    /// </summary>
    /// <param name="floor">The build's <c>minSdkVersion</c>.</param>
    /// <param name="builtAgainst">The <c>Reeve.PluginAbstractions</c> version the build was compiled against.</param>
    public static SdkCompatibilityVerdict JudgeFloorBound(SemVer floor, SemVer builtAgainst) =>
        floor.Major == builtAgainst.Major && floor >= builtAgainst
            ? new SdkCompatibilityVerdict(SdkCompatibilityOutcome.Compatible, null, null)
            : new SdkCompatibilityVerdict(
                SdkCompatibilityOutcome.FloorBelowBuild,
                FloorBelowBuildCode,
                $"The build declares minSdkVersion {floor} but was compiled against Reeve SDK {builtAgainst}. "
                + $"Its floor must be in the {builtAgainst.Major}.x line and at or above {builtAgainst}. Pack the plugin again.");

    /// <summary>
    /// Reads the version of <c>Reeve.PluginAbstractions</c> a build was compiled against from the root of its
    /// <c>deps.json</c>: the version in the <c>libraries</c> key <c>Reeve.PluginAbstractions/{version}</c>. Feed it to
    /// <see cref="JudgeFloorBound"/>.
    /// </summary>
    /// <returns>The version, or <see langword="null"/> when the file names none or names one that is not a version.</returns>
    public static SemVer? BuiltAgainst(JsonElement deps)
    {
        if (deps.ValueKind != JsonValueKind.Object || !deps.TryGetProperty("libraries", out var libraries)
            || libraries.ValueKind != JsonValueKind.Object)
            return null;
        foreach (var library in libraries.EnumerateObject())
            if (library.Name.StartsWith("Reeve.PluginAbstractions/", StringComparison.OrdinalIgnoreCase))
                return SemVer.TryParse(library.Name[(library.Name.IndexOf('/') + 1)..], out var version) ? version : null;
        return null;
    }

    internal static void RequireProvided(SemVer provided)
    {
        if (provided == default)
            throw new ArgumentException("The provided SDK version is 0.0.0, which no host provides; pass the version of the loaded Reeve.PluginAbstractions.", nameof(provided));
    }

    /// <summary>Judges one build declaration against the SDK version a host provides.</summary>
    public static SdkCompatibilityVerdict JudgeBuild(SemVer provided, PluginBuildDeclaration build) =>
        Judge(provided, build.SdkFloor);
}
