using System.Text.Json;
using Reeve.PluginPackaging;
using Reeve.PluginPackaging.Versioning;

namespace Reeve.PluginDev;

internal sealed record NativeBuildChoice(
    PluginBuildRefusal? Refusal, int? RequiredRuntimeMajor, SemVer? RequiredSdkVersion, PluginBuildDeclaration? Build,
    string? Detail = null)
{
    public static NativeBuildChoice Of(JsonElement root, int runtimeMajor, SemVer? sdkVersion)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return new NativeBuildChoice(PluginBuildRefusal.NoBuilds, null, null, null);
        if (string.Equals(Text(root, "loader")?.Trim(), "wasm", StringComparison.OrdinalIgnoreCase))
            return new NativeBuildChoice(null, null, null, null);
        var reading = PluginBuildsReader.Read(root.GetRawText());
        if (reading.InvalidDetail is not null)
            return new NativeBuildChoice(PluginBuildRefusal.NoBuilds, null, null, null, reading.InvalidDetail);
        if (string.IsNullOrWhiteSpace(Text(root, "dllAssetName")) || reading.Builds.Count == 0)
            return new NativeBuildChoice(PluginBuildRefusal.NoBuilds, null, null, null);
        if (!reading.IsList)
            return new NativeBuildChoice(null, null, null, reading.Builds[0]);
        return PluginBuildSelector.Select(reading.Builds, runtimeMajor, sdkVersion, warnOnFloor: false) switch
        {
            PluginBuildSelection.Selected selected => new NativeBuildChoice(null, null, null, selected.Build),
            PluginBuildSelection.Refused refused => new NativeBuildChoice(
                refused.Reason, refused.RequiredRuntimeMajor, refused.RequiredSdkVersion, null, refused.Verdict?.Message)
            {
                Verdict = refused.Verdict,
            },
            _ => new NativeBuildChoice(PluginBuildRefusal.NoBuilds, null, null, null),
        };
    }

    public SdkCompatibilityVerdict? Verdict { get; init; }

    public static SemVer? LowestFloorOf(JsonElement root)
    {
        var reading = PluginBuildsReader.Read(root.GetRawText());
        return reading.InvalidDetail is not null || reading.Builds.Count == 0
            ? null
            : PluginBuildsReader.LowestFloor(reading.Builds);
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
