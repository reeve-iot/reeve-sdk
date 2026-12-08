using System.Security.Cryptography;
using System.Text;

namespace Reeve.PluginPackaging;

/// <summary>
/// The canonical digest of every file in one native plugin build, the thing a build signature covers.
/// </summary>
/// <remarks>
/// The listing is one line per regular file below the build directory, in the format <c>sha256sum</c> prints:
/// <c>&lt;lowercase hex SHA-256&gt;  &lt;path relative to the build directory, '/' separated&gt;\n</c>, ordered by the
/// path's UTF-8 bytes. The digest is the lowercase hex SHA-256 of that listing. The signed payload is
/// <see cref="PayloadPrefix"/>, the digest, a colon and the <see cref="PluginManifestDigest"/> of the manifest, UTF-8
/// encoded, so a signature covers the manifest as well as the files. Two files at the top of the build directory are left
/// out because the host writes them itself: <c>reeve-plugin.json</c> (it carries the signature) and
/// <c>.artifact-sha256</c>. Symbolic links, paths containing a backslash or a line break, and two paths that encode to
/// the same UTF-8 bytes are refused, so the listing is unambiguous and matches
/// <c>find . -type f -printf '%P\0' | LC_ALL=C sort -z | xargs -0 sha256sum</c>.
/// Third-party assemblies and the native libraries of every runtime identifier are files of the build like any other:
/// the publisher's one signature covers all of them, whichever the host ends up loading.
/// </remarks>
public static class PluginBuildDigest
{
    /// <summary>The text a signed payload starts with.</summary>
    public const string PayloadPrefix = "reeve-build-v2:";

    /// <summary>The text a single-file artefact's signed payload starts with.</summary>
    public const string SingleFilePayloadPrefix = "reeve-file-v2:";

    private static readonly string[] HostWrittenTopLevelFiles = ["reeve-plugin.json", ".artifact-sha256"];

    /// <summary>The regular files of a build in the order the listing has them, without hashing them.</summary>
    /// <param name="buildDirectory">The build directory.</param>
    /// <returns>The files ordered by the UTF-8 bytes of their relative path, the two top-level files the host writes left out.</returns>
    /// <exception cref="PluginBuildDigestException">The build holds a link, a path containing a backslash or a line break, or two paths with the same UTF-8 bytes.</exception>
    public static IReadOnlyList<PluginBuildFile> Files(string buildDirectory)
    {
        ArgumentNullException.ThrowIfNull(buildDirectory);

        var root = Path.GetFullPath(buildDirectory);
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = 0,
            IgnoreInaccessible = false,
            ReturnSpecialDirectories = false,
        };

        var found = new List<(PluginBuildFile File, byte[] Utf8)>();
        foreach (var info in new DirectoryInfo(root).EnumerateFileSystemInfos("*", options))
        {
            if (info.LinkTarget is not null)
                throw new PluginBuildDigestException($"The build holds a link, '{Relative(root, info.FullName)}'; a build is regular files only.");
            if (info is DirectoryInfo)
                continue;

            var relative = Relative(root, info.FullName);
            if (!IsListable(relative))
                throw new PluginBuildDigestException($"The build holds a file whose path cannot be listed unambiguously: '{relative}'.");
            if (IsHostWritten(relative))
                continue;

            found.Add((new PluginBuildFile(relative, info.FullName), Encoding.UTF8.GetBytes(relative)));
        }

        found.Sort((a, b) => CompareUtf8(a.Utf8, b.Utf8));
        for (var i = 1; i < found.Count; i++)
        {
            if (CompareUtf8(found[i - 1].Utf8, found[i].Utf8) == 0)
                throw new PluginBuildDigestException($"The build holds two files whose paths have the same UTF-8 bytes, '{found[i - 1].File.RelativePath}' and '{found[i].File.RelativePath}'; rename them so that every path is valid Unicode.");
        }

        return found.Select(f => f.File).ToList();
    }

    /// <summary>The digest of the listing of the given files: the lowercase hex SHA-256 of one <c>&lt;sha256&gt;  &lt;relative path&gt;\n</c> line per file, in the order given.</summary>
    /// <param name="files">The lowercase hex SHA-256 and the relative path of each file, in the order <see cref="Files"/> returns them.</param>
    /// <returns>The lowercase hex SHA-256 of the listing.</returns>
    /// <exception cref="ArgumentException">A hash that is not 64 lowercase hex characters, an empty path, a path containing a backslash or a line break, a top-level file the host writes, or entries not in strictly ascending order of the path's UTF-8 bytes (a repeated path included).</exception>
    public static string DigestOf(IEnumerable<(string Sha256, string RelativePath)> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        var listing = new StringBuilder();
        byte[]? previous = null;
        string? previousPath = null;
        foreach (var (sha256, relative) in files)
        {
            if (sha256 is null || !IsLowercaseSha256(sha256))
                throw new ArgumentException($"The hash of '{relative}' is not 64 lowercase hex characters; pass the lowercase hex SHA-256 of the file.", nameof(files));
            if (string.IsNullOrEmpty(relative) || !IsListable(relative))
                throw new ArgumentException($"The path '{relative}' cannot be listed; pass the relative paths Files returns.", nameof(files));
            if (IsHostWritten(relative))
                throw new ArgumentException($"The path '{relative}' is a file the host writes and is never listed; pass the files Files returns.", nameof(files));
            var utf8 = Encoding.UTF8.GetBytes(relative);
            if (previous is not null && CompareUtf8(previous, utf8) >= 0)
                throw new ArgumentException($"The path '{relative}' does not follow '{previousPath}' in ascending order of UTF-8 bytes; pass the files in the order Files returns them, each path once.", nameof(files));

            listing.Append(sha256).Append("  ").Append(relative).Append('\n');
            previous = utf8;
            previousPath = relative;
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(listing.ToString()))).ToLowerInvariant();
    }

    /// <summary>Whether the build holds its entry file and nothing else.</summary>
    /// <param name="files">The files <see cref="Files"/> returns.</param>
    /// <param name="entryFileName">The file name of the entry assembly.</param>
    /// <returns>True when the list holds exactly one file and its relative path is <paramref name="entryFileName"/>.</returns>
    public static bool IsEntryOnly(IReadOnlyList<PluginBuildFile> files, string entryFileName)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(entryFileName);

        return files.Count == 1 && string.Equals(files[0].RelativePath, entryFileName, StringComparison.Ordinal);
    }

    /// <summary>Hashes the files <see cref="Files"/> returns and digests them with <see cref="DigestOf"/>.</summary>
    /// <param name="buildDirectory">The build directory.</param>
    /// <param name="entryFileName">The file name of the entry assembly.</param>
    /// <exception cref="PluginBuildDigestException">The build holds a link, a path containing a backslash or a line break, or two paths with the same UTF-8 bytes.</exception>
    public static PluginBuildListing Compute(string buildDirectory, string entryFileName)
    {
        ArgumentNullException.ThrowIfNull(buildDirectory);
        ArgumentNullException.ThrowIfNull(entryFileName);

        var files = Files(buildDirectory);
        var hashed = new List<(string Sha256, string RelativePath)>(files.Count);
        foreach (var file in files)
        {
            using var stream = File.OpenRead(file.FullPath);
            hashed.Add((Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant(), file.RelativePath));
        }

        return new PluginBuildListing(DigestOf(hashed), files.Count, IsEntryOnly(files, entryFileName));
    }

    /// <summary>The bytes a native build's signature covers: <see cref="PayloadPrefix"/>, the digest, a colon and the manifest digest, UTF-8 encoded.</summary>
    /// <param name="digest">The digest <see cref="Compute"/> returns.</param>
    /// <param name="manifestDigest">The digest <see cref="PluginManifestDigest.Compute"/> returns.</param>
    public static byte[] Payload(string digest, string manifestDigest) =>
        Encoding.UTF8.GetBytes($"{PayloadPrefix}{digest}:{manifestDigest}");

    /// <summary>The bytes a single-file artefact's signature covers: <see cref="SingleFilePayloadPrefix"/>, its lowercase hex SHA-256, a colon and the manifest digest, UTF-8 encoded.</summary>
    /// <param name="sha256Hex">The lowercase hex SHA-256 of the file.</param>
    /// <param name="manifestDigest">The digest <see cref="PluginManifestDigest.Compute"/> returns.</param>
    public static byte[] SingleFilePayload(string sha256Hex, string manifestDigest) =>
        Encoding.UTF8.GetBytes($"{SingleFilePayloadPrefix}{sha256Hex}:{manifestDigest}");

    private static bool IsListable(string relative) =>
        !relative.Contains('\\') && !relative.Contains('\n') && !relative.Contains('\r');

    private static bool IsHostWritten(string relative) =>
        !relative.Contains('/') && HostWrittenTopLevelFiles.Contains(relative, StringComparer.Ordinal);

    private static bool IsLowercaseSha256(string value) =>
        value.Length == 64 && value.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    private static int CompareUtf8(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right) =>
        left.SequenceCompareTo(right);

    private static string Relative(string root, string path) =>
        Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
}

/// <param name="Digest">Lowercase hex SHA-256 of the canonical listing.</param>
/// <param name="FileCount">Number of files the listing covers.</param>
/// <param name="EntryOnly">The build is the entry assembly and nothing else, so a signature over the entry alone covers it.</param>
public sealed record PluginBuildListing(string Digest, int FileCount, bool EntryOnly);

/// <param name="RelativePath">The path within the build directory, '/' separated, as the listing writes it.</param>
/// <param name="FullPath">The file's full path on disk.</param>
public sealed record PluginBuildFile(string RelativePath, string FullPath);

public sealed class PluginBuildDigestException(string message) : Exception(message);
