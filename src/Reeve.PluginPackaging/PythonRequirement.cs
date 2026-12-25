using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Reeve.PluginPackaging;

/// <summary>
/// Which Python a plugin written in Python needs: the member <c>python</c> of a manifest and of <see cref="NativePluginFile"/>.
/// It either lists <see cref="Versions"/> or has a <see cref="Minimum"/>.
/// </summary>
public sealed partial record PythonRequirement
{
    internal const string Member = "python";

    private const string VersionsField = "versions";
    private const string MinimumField = "minimum";
    private const int MaxVersions = 8;

    private PythonRequirement(IReadOnlyList<Version> versions, Version? minimum) => (Versions, Minimum) = (versions, minimum);

    /// <summary>The versions the plugin runs on, and no other, as major and minor in ascending order; empty when it has a <see cref="Minimum"/>.</summary>
    public IReadOnlyList<Version> Versions { get; }

    /// <summary>The first version the plugin runs on, as major and minor, when it runs on every later one too; <see langword="null"/> when it lists <see cref="Versions"/>.</summary>
    public Version? Minimum { get; }

    /// <summary>Reads the member <c>python</c>.</summary>
    /// <param name="root">The object that has the member: a manifest or the content of <see cref="NativePluginFile"/>.</param>
    /// <returns>The requirement, or <see langword="null"/> when the object has no such member.</returns>
    /// <exception cref="PluginManifestException">The member is not well formed.</exception>
    public static PythonRequirement? Read(JsonElement root)
    {
        if (!root.TryGetProperty(Member, out var python))
            return null;
        if (python.ValueKind != JsonValueKind.Object)
            throw Invalid($"'{Member}' must be an object.");

        var hasVersions = python.TryGetProperty(VersionsField, out var versions);
        var hasMinimum = python.TryGetProperty(MinimumField, out var minimum);
        if (hasVersions == hasMinimum)
            throw Invalid($"'{Member}' requires exactly one of '{VersionsField}' and '{MinimumField}'.");
        return hasMinimum
            ? new PythonRequirement([], ReadVersion(minimum, MinimumField))
            : new PythonRequirement(ReadVersions(versions), null);
    }

    /// <summary>Whether the plugin runs on a version of Python.</summary>
    /// <param name="version">The version, with or without its patch, which does not matter.</param>
    public bool Includes(Version version)
    {
        ArgumentNullException.ThrowIfNull(version);
        var minor = new Version(version.Major, version.Minor);
        return Minimum is null ? Versions.Contains(minor) : minor >= Minimum;
    }

    /// <summary>Whether two requirements ask for the same Python.</summary>
    /// <param name="other">The other requirement.</param>
    public bool Equals(PythonRequirement? other) =>
        other is not null && Minimum == other.Minimum && Versions.SequenceEqual(other.Versions);

    /// <inheritdoc/>
    public override int GetHashCode() => ToString().GetHashCode(StringComparison.Ordinal);

    /// <summary>The requirement in words, such as <c>Python 3.14, 3.15</c> or <c>Python 3.13 or later</c>.</summary>
    public override string ToString() =>
        Minimum is null ? $"Python {string.Join(", ", Versions)}" : $"Python {Minimum} or later";

    internal JsonObject ToNode() => Minimum is null
        ? new JsonObject { [VersionsField] = new JsonArray([.. Versions.Select(version => JsonValue.Create(version.ToString()))]) }
        : new JsonObject { [MinimumField] = Minimum.ToString() };

    private static List<Version> ReadVersions(JsonElement list)
    {
        if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() is 0 or > MaxVersions)
            throw Invalid($"'{Member}.{VersionsField}' must list one to {MaxVersions} versions.");

        var versions = new List<Version>();
        foreach (var entry in list.EnumerateArray())
        {
            var version = ReadVersion(entry, VersionsField);
            if (versions.Count > 0 && version <= versions[^1])
                throw Invalid($"'{Member}.{VersionsField}' must be in ascending order with each version once; '{version}' follows '{versions[^1]}'.");
            versions.Add(version);
        }
        return versions;
    }

    private static Version ReadVersion(JsonElement value, string field) =>
        value.ValueKind == JsonValueKind.String && value.GetString() is { } text && VersionFormat.IsMatch(text)
            ? Version.Parse(text)
            : throw Invalid($"'{Member}.{field}' has {value.GetRawText()}, which is not a version of the form '3.N'.");

    [GeneratedRegex(@"^3\.(0|[1-9][0-9]{0,2})\z")]
    private static partial Regex VersionFormat { get; }

    private static PluginManifestException Invalid(string message) => new(PluginManifestReasons.InvalidManifest, message);
}
