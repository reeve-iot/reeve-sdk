using System.Text.Json;
using Reeve.PluginAbstractions;
using Reeve.PluginPackaging.Declarations;

namespace Reeve.PluginPackaging;

public sealed record PluginManifestDocument(
    string PluginTypeId,
    string Version,
    string DisplayName,
    string? DllAssetName,
    string Sha256,
    IReadOnlyList<string> Capabilities,
    SemVer? SdkFloor,
    string? Signature,
    string? SignedBy,
    PluginManifestPermissions Permissions,
    JsonElement? Deployment,
    bool PluginTypeIdWasPadded,
    IReadOnlyList<PluginBuildDeclaration>? Builds,
    PluginDeclaration? Declared,
    string? DeclaredProblem)
{
    /// <summary>The program of a plugin that is a native program; <see langword="null"/> for a .NET plugin, which has a <see cref="DllAssetName"/>.</summary>
    public string? Executable { get; init; }

    /// <summary>The Python a plugin written in Python needs; <see langword="null"/> for every other plugin.</summary>
    public PythonRequirement? Python { get; init; }

    /// <summary>The file at the top of every build that the host starts or loads, and that a build's <c>sha256</c> is of.</summary>
    public string? EntryFileName => DllAssetName ?? Executable;
}
