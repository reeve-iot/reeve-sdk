namespace Reeve.PluginPackaging;

public enum SdkCompatibilityOutcome
{
    Compatible,
    TooOld,
    MajorMismatch,
    FloorMissing,
}

public sealed record SdkCompatibilityVerdict(SdkCompatibilityOutcome Outcome, string? ReasonCode, string? Message)
{
    public bool IsCompatible => Outcome == SdkCompatibilityOutcome.Compatible;

    public bool IsWarnable => Outcome == SdkCompatibilityOutcome.TooOld;
}

public static class SdkCompatibility
{
    public const string TooOldCode = "sdk_too_old";
    public const string MajorMismatchCode = "sdk_major_mismatch";
    public const string FloorMissingCode = "sdk_floor_missing";

    public static SdkCompatibilityVerdict Judge(SemVer provided, SemVer? floor) =>
        new(SdkCompatibilityOutcome.Compatible, null, null);

    public static SdkCompatibilityVerdict JudgeBuild(SemVer provided, PluginBuildDeclaration build) =>
        Judge(provided, build.SdkFloor);
}
