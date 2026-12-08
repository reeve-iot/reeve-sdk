using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Reeve.PluginPackaging;

/// <summary>
/// The digest of a plugin manifest that a signature covers.
/// </summary>
/// <remarks>
/// The digest is the lowercase hex SHA-256 of the RFC 8785 (JCS) canonical JSON, UTF-8 encoded, of the manifest
/// <c>reeve-plugin.json</c> reduced to what one signature covers. For a native build, named by its
/// <c>targetFramework</c>, the manifest keeps every top-level member except <see cref="SignatureMember"/> and
/// <see cref="DeclaredDigestMember"/>, and <see cref="BuildsMember"/> is replaced by an array that holds only that
/// build's entry, without its own <see cref="SignatureMember"/> and <see cref="DeclaredDigestMember"/>. The signature
/// therefore covers the top-level fields (permissions, sidecar images, version), the build's own floor,
/// <c>targetFramework</c> and <c>sha256</c>, and nothing of the other builds, so adding a build never invalidates
/// another one. For a single-file artefact, whose manifest has no <c>builds</c>, the manifest keeps every member except
/// <see cref="SignatureMember"/> and <see cref="DeclaredDigestMember"/>. Member names are ordered by UTF-16 code units.
/// The whole text is checked, the removed members included: a duplicate member name anywhere is refused, and so is a
/// number that is not an integer within ±2^53 written without a fraction or an exponent (the ECMAScript number
/// formatting JCS requires for other numbers is not implemented). The text must be decoded, without a byte order
/// mark: a leading U+FEFF is refused as invalid JSON.
/// </remarks>
public static partial class PluginManifestDigest
{
    /// <summary>The member that holds a signature, at the top level of a flat manifest and in a build.</summary>
    public const string SignatureMember = "signature";

    /// <summary>The member that lists the builds, with their signatures.</summary>
    public const string BuildsMember = "builds";

    /// <summary>The member, in a build or at the top level of a flat manifest, that declares the manifest digest the signer computed.</summary>
    public const string DeclaredDigestMember = "manifestSha256";

    private const long MaxSafeInteger = 9007199254740991;

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    [GeneratedRegex(@"^(0|-?[1-9][0-9]*)\z")]
    private static partial Regex IntegerLexeme();

    /// <summary>Computes the manifest digest one signature covers.</summary>
    /// <param name="manifestJson">The decoded text of <c>reeve-plugin.json</c>, without a byte order mark.</param>
    /// <param name="targetFramework">The <c>targetFramework</c> of the native build the signature belongs to, or null for a single-file artefact.</param>
    /// <exception cref="PluginManifestDigestException">The text is not a JSON object, holds a duplicate member name or a number that is not an integer within ±2^53, or names no build, or two builds, with this <paramref name="targetFramework"/>.</exception>
    public static string Compute(string manifestJson, string? targetFramework = null) =>
        Convert.ToHexString(SHA256.HashData(Canonicalize(manifestJson, targetFramework))).ToLowerInvariant();

    /// <summary>The canonical UTF-8 bytes <see cref="Compute"/> hashes.</summary>
    /// <param name="manifestJson">The decoded text of <c>reeve-plugin.json</c>, without a byte order mark.</param>
    /// <param name="targetFramework">The <c>targetFramework</c> of the native build the signature belongs to, or null for a single-file artefact.</param>
    /// <exception cref="PluginManifestDigestException">See <see cref="Compute"/>.</exception>
    public static byte[] Canonicalize(string manifestJson, string? targetFramework = null)
    {
        ArgumentNullException.ThrowIfNull(manifestJson);
        try
        {
            using var document = JsonDocument.Parse(manifestJson, new JsonDocumentOptions { MaxDepth = 64 });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new PluginManifestDigestException("The manifest must be a JSON object.");
            WriteObject(new StringBuilder(), document.RootElement, "$", Scope.Whole, null);
            if (targetFramework is not null && !document.RootElement.TryGetProperty(BuildsMember, out _))
                throw new PluginManifestDigestException($"The manifest holds no '{BuildsMember}' to take the digest of the build '{targetFramework}' from.");
            var text = new StringBuilder();
            WriteObject(text, document.RootElement, "$", targetFramework is null ? Scope.Flat : Scope.TopLevelOfBuild, targetFramework);
            return StrictUtf8.GetBytes(text.ToString());
        }
        catch (JsonException ex)
        {
            throw new PluginManifestDigestException($"The manifest is not valid JSON: {ex.Message}");
        }
        catch (Exception ex) when (ex is EncoderFallbackException or InvalidOperationException)
        {
            throw new PluginManifestDigestException("The manifest holds a string with an unpaired UTF-16 surrogate; replace it with the character it stands for.");
        }
    }

    private enum Scope { Whole, Flat, TopLevelOfBuild, BuildEntry, Inner }

    private static void WriteValue(StringBuilder text, JsonElement value, string path)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                WriteObject(text, value, path, Scope.Inner, null);
                break;
            case JsonValueKind.Array:
                text.Append('[');
                var index = 0;
                foreach (var item in value.EnumerateArray())
                {
                    if (index > 0) text.Append(',');
                    WriteValue(text, item, $"{path}[{index}]");
                    index++;
                }
                text.Append(']');
                break;
            case JsonValueKind.String:
                WriteString(text, value.GetString()!);
                break;
            case JsonValueKind.Number:
                text.Append(Integer(value.GetRawText(), path));
                break;
            case JsonValueKind.True:
                text.Append("true");
                break;
            case JsonValueKind.False:
                text.Append("false");
                break;
            default:
                text.Append("null");
                break;
        }
    }

    private static void WriteObject(StringBuilder text, JsonElement value, string path, Scope scope, string? targetFramework)
    {
        var members = new SortedDictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in value.EnumerateObject())
        {
            if (!members.TryAdd(property.Name, property.Value))
                throw new PluginManifestDigestException($"The manifest declares the member '{property.Name}' twice at {path}; remove one of them.");
        }

        text.Append('{');
        var first = true;
        foreach (var (name, member) in members)
        {
            var childPath = $"{path}.{name}";
            if ((scope is Scope.Flat or Scope.TopLevelOfBuild or Scope.BuildEntry) && (name is SignatureMember or DeclaredDigestMember))
                continue;
            if (!first) text.Append(',');
            first = false;
            WriteString(text, name);
            text.Append(':');
            if (scope == Scope.TopLevelOfBuild && name == BuildsMember)
                WriteBuilds(text, member, childPath, targetFramework!);
            else
                WriteValue(text, member, childPath);
        }
        text.Append('}');
    }

    private static void WriteBuilds(StringBuilder text, JsonElement builds, string path, string targetFramework)
    {
        var matches = builds.ValueKind == JsonValueKind.Array
            ? builds.EnumerateArray()
                .Select((entry, index) => (entry, index))
                .Where(pair => pair.entry.ValueKind == JsonValueKind.Object
                    && pair.entry.TryGetProperty("targetFramework", out var framework)
                    && framework.ValueKind == JsonValueKind.String
                    && string.Equals(framework.GetString(), targetFramework, StringComparison.Ordinal))
                .ToList()
            : [];
        if (matches.Count != 1)
            throw new PluginManifestDigestException(
                $"The manifest must hold exactly one build with targetFramework '{targetFramework}' to take its digest, and holds {matches.Count}.");

        text.Append('[');
        WriteObject(text, matches[0].entry, $"{path}[{matches[0].index}]", Scope.BuildEntry, null);
        text.Append(']');
    }

    private static string Integer(string lexeme, string path)
    {
        if (!IntegerLexeme().IsMatch(lexeme)
            || !long.TryParse(lexeme, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var number)
            || number is > MaxSafeInteger or < -MaxSafeInteger)
            throw new PluginManifestDigestException(
                $"The number {lexeme} at {path} is not an integer within ±9007199254740991 written without a fraction or an exponent. "
                + "Write it as such an integer, or as a string.");
        return lexeme;
    }

    private static void WriteString(StringBuilder text, string value)
    {
        text.Append('"');
        foreach (var c in value)
        {
            switch (c)
            {
                case '"': text.Append("\\\""); break;
                case '\\': text.Append("\\\\"); break;
                case '\b': text.Append("\\b"); break;
                case '\t': text.Append("\\t"); break;
                case '\n': text.Append("\\n"); break;
                case '\f': text.Append("\\f"); break;
                case '\r': text.Append("\\r"); break;
                case < ' ': text.Append("\\u").Append(((int)c).ToString("x4")); break;
                default: text.Append(c); break;
            }
        }
        text.Append('"');
    }
}

/// <summary>A manifest cannot be put into the canonical form its digest is computed over.</summary>
public sealed class PluginManifestDigestException(string message) : Exception(message);
