using System.Text.Json;
using System.Text.Json.Nodes;
using Reeve.PluginPackaging.Declarations;

namespace Reeve.PluginPackaging;

/// <summary>
/// The file <see cref="FileName"/> at the top of every build of a plugin that is a native program. It says what a host
/// reads from the assembly of a .NET plugin: the type, the version, the program to start and the declaration.
/// </summary>
/// <param name="PluginTypeId">The plugin type id of the manifest.</param>
/// <param name="Version">The version of the plugin.</param>
/// <param name="Executable">The file name of the program, at the top of the build directory.</param>
/// <param name="Declared">The declaration of the manifest.</param>
public sealed record NativePluginFile(string PluginTypeId, string Version, string Executable, PluginDeclaration Declared)
{
    /// <summary>The name of the file. A build is a native program when it has this file.</summary>
    public const string FileName = "reeve-native.json";

    private const int CurrentSchemaVersion = 1;

    /// <summary>The Python the plugin needs, as in the manifest; <see langword="null"/> for a plugin that is not written in Python.</summary>
    public PythonRequirement? Python { get; init; }

    /// <summary>Whether a build directory holds a native program.</summary>
    /// <param name="buildDirectory">The build directory.</param>
    public static bool IsIn(string buildDirectory) => File.Exists(Path.Combine(buildDirectory, FileName));

    /// <summary>Reads the file of a build directory.</summary>
    /// <param name="buildDirectory">The build directory.</param>
    /// <exception cref="PluginManifestException">The content is not a valid file of this kind.</exception>
    public static NativePluginFile ReadFrom(string buildDirectory)
    {
        var file = new FileInfo(Path.Combine(buildDirectory, FileName));
        return file.Length <= PluginManifestLimits.MaxManifestBytes
            ? Parse(File.ReadAllText(file.FullName))
            : throw Invalid($"it is larger than {PluginManifestLimits.MaxManifestBytes} bytes");
    }

    /// <summary>Reads the text of the file.</summary>
    /// <param name="json">The decoded text.</param>
    /// <exception cref="PluginManifestException">The text is not a valid file of this kind.</exception>
    public static NativePluginFile Parse(string json)
    {
        JsonDocument document;
        try { document = JsonDocument.Parse(json); }
        catch (JsonException ex) { throw Invalid("it is not valid JSON", ex); }

        using (document)
        {
            try { return Read(document.RootElement); }
            catch (InvalidOperationException ex) { throw Invalid("it holds text that is not Unicode", ex); }
        }
    }

    /// <summary>Compares the file with the manifest of its package.</summary>
    /// <param name="manifest">The manifest, as <see cref="PluginManifestReader.Read"/> returns it.</param>
    /// <returns>The path of the first member that differs, or <see langword="null"/> when the file describes the plugin of the manifest. Letter case does not tell two plugin type ids apart.</returns>
    public string? FirstDifference(PluginManifestDocument manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        if (!string.Equals(PluginTypeId, manifest.PluginTypeId, StringComparison.OrdinalIgnoreCase)) return "pluginTypeId";
        if (Version != manifest.Version) return "version";
        if (Executable != manifest.Executable) return "executable";
        if (Python != manifest.Python) return PythonRequirement.Member;
        if (manifest.Declared is null) return PluginDeclarationSchema.Member;
        return PluginDeclarations.FirstDifference(manifest.Declared, Declared) is { } difference
            ? $"{PluginDeclarationSchema.Member}.{difference}"
            : null;
    }

    /// <summary>The text of the file.</summary>
    public string ToJson()
    {
        var file = new JsonObject
        {
            ["schemaVersion"] = CurrentSchemaVersion,
            ["pluginTypeId"] = PluginTypeId,
            ["version"] = Version,
            ["executable"] = Executable,
            [PluginDeclarationSchema.Member] = PluginDeclarations.ToNode(Declared),
        };
        if (Python is not null) file[PythonRequirement.Member] = Python.ToNode();
        return file.ToJsonString();
    }

    /// <summary>Writes the file into a build directory.</summary>
    /// <param name="buildDirectory">The build directory.</param>
    public void WriteTo(string buildDirectory) => File.WriteAllText(Path.Combine(buildDirectory, FileName), ToJson());

    private static NativePluginFile Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            throw Invalid("it is not an object");
        if (!root.TryGetProperty("schemaVersion", out var schema) || schema.ValueKind != JsonValueKind.Number
            || !schema.TryGetInt32(out var schemaVersion) || schemaVersion < CurrentSchemaVersion)
            throw Invalid($"'schemaVersion' is not a number of at least {CurrentSchemaVersion}");

        var pluginTypeId = Text(root, "pluginTypeId");
        var version = Text(root, "version");
        var executable = Text(root, "executable");
        if (!PluginManifestReader.IsExecutableName(executable))
            throw Invalid($"'executable' is not a file name: '{executable}'");
        var python = PythonRequirement.Read(root);
        var declared = ManifestDeclarationReader.Read(root, pluginTypeId);
        return new NativePluginFile(pluginTypeId, version, executable,
            declared.Declaration ?? throw new PluginManifestException(
                PluginManifestReasons.InvalidDeclaration, declared.Problem ?? $"{FileName} has no '{PluginDeclarationSchema.Member}' section."))
        {
            Python = python,
        };
    }

    private static string Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { } text
            && !string.IsNullOrWhiteSpace(text)
            ? text
            : throw Invalid($"it requires a non-empty '{name}'");

    private static PluginManifestException Invalid(string problem, Exception? cause = null) =>
        new(PluginManifestReasons.InvalidManifest, $"{FileName} cannot be read: {problem}.", cause);
}
