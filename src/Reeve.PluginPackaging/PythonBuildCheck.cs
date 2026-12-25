using System.Text.RegularExpressions;

namespace Reeve.PluginPackaging;

/// <summary>
/// Checks what a build of a plugin written in Python has beyond a native program: the directory <c>packages</c> with the
/// Python packages that fit every version, and a directory such as <c>packages-cp314</c> per version with those that fit one.
/// </summary>
public static partial class PythonBuildCheck
{
    private const string Packages = "packages";
    private const string VersionPackages = "packages-cp3";

    /// <summary>The first SDK version whose hosts read the member <c>python</c>, the lowest <c>minSdkVersion</c> of a plugin written in Python.</summary>
    public static SemVer FirstSdkVersion { get; } = new(1, 15, 0);

    /// <summary>Says why a <c>minSdkVersion</c> is not one a plugin written in Python can have.</summary>
    /// <param name="floor">The <c>minSdkVersion</c> of the manifest or of a build.</param>
    /// <returns>The reason, or <see langword="null"/> when the version is at or above <see cref="FirstSdkVersion"/>.</returns>
    public static string? FloorRefusal(SemVer floor) => floor < FirstSdkVersion
        ? $"The manifest has '{PythonRequirement.Member}', which a Reeve that provides an SDK older than {FirstSdkVersion} does not know, "
            + $"but its minSdkVersion is {floor}. Set minSdkVersion to {FirstSdkVersion} or newer."
        : null;

    /// <summary>Says why the Python packages of a build do not fit its manifest or its platform. Call <see cref="NativeBuildCheck.Refusal"/> first.</summary>
    /// <param name="files">The files of the build, as <see cref="PluginBuildDigest.Files"/> returns them.</param>
    /// <param name="python">The member <c>python</c> of the manifest.</param>
    /// <param name="runtimeIdentifier">The <c>runtimeIdentifier</c> of the build, one of <see cref="PluginRuntimeIdentifiers.All"/>.</param>
    /// <returns>The reason, or <see langword="null"/> when there is a directory for every listed version or for none and for no other version, every extension module for one version lies in the directory of that version, and no package has an ELF file for another architecture.</returns>
    public static string? Refusal(IReadOnlyList<PluginBuildFile> files, PythonRequirement python, string runtimeIdentifier)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(python);

        return DirectoryProblem(files, python, runtimeIdentifier)
            ?? files.Select(file => FileProblem(file, runtimeIdentifier)).FirstOrDefault(problem => problem is not null);
    }

    private static string? DirectoryProblem(IReadOnlyList<PluginBuildFile> files, PythonRequirement python, string runtimeIdentifier)
    {
        var present = files.Select(file => TopOf(file.RelativePath))
            .Where(name => name.StartsWith(VersionPackages, StringComparison.Ordinal)).Distinct().ToList();
        if (present.Count == 0)
            return null;
        if (python.Minimum is not null)
            return $"The {runtimeIdentifier} build contains the directory '{present[0]}' for one version of Python, but the manifest has 'python.minimum'. "
                + $"List the versions the plugin runs on in 'python.versions', or remove the directory and use packages that fit every version, in '{Packages}'.";

        var listed = python.Versions.Select(version => $"packages-cp{version.Major}{version.Minor}").ToList();
        if (present.Except(listed).FirstOrDefault() is { } unlisted)
            return $"The {runtimeIdentifier} build contains the directory '{unlisted}', but 'python.versions' lists only {string.Join(", ", python.Versions)}. "
                + "Add the version of the directory to the list or remove the directory.";
        return listed.Except(present).FirstOrDefault() is { } missing
            ? $"The {runtimeIdentifier} build contains '{present[0]}' but no '{missing}', whose version 'python.versions' lists too. "
                + "Add the directory with the packages built for that version or remove the version from the list."
            : null;
    }

    private static string? FileProblem(PluginBuildFile file, string runtimeIdentifier)
    {
        var top = TopOf(file.RelativePath);
        if (ModuleForOneVersion.Match(file.RelativePath) is { Success: true } module
            && VersionPackages + module.Groups["minor"].Value is var directory && top != directory)
            return $"The file '{file.RelativePath}' of the {runtimeIdentifier} build runs only on Python 3.{module.Groups["minor"].Value}. "
                + $"Put its package into '{directory}' and list the version in 'python.versions', or use a build of the package that fits every version.";
        return (top == Packages || top.StartsWith(VersionPackages, StringComparison.Ordinal))
            && NativeBuildCheck.IsForAnotherArchitecture(file.FullPath, runtimeIdentifier)
            ? $"The file '{file.RelativePath}' of the {runtimeIdentifier} build is built for another architecture. Use the build of its package for {runtimeIdentifier}."
            : null;
    }

    private static string TopOf(string relativePath) => relativePath.Split('/', 2)[0];

    [GeneratedRegex(@"\.cpython-3(?<minor>[0-9]+)-[^/]*\.so\z")]
    private static partial Regex ModuleForOneVersion { get; }
}
