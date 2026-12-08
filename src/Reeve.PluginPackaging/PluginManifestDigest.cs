using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Reeve.PluginPackaging;

/// <summary>
/// The digest of a plugin manifest that a build signature covers.
/// </summary>
/// <remarks>
/// The digest is the lowercase hex SHA-256 of the RFC 8785 (JCS) canonical JSON of <c>reeve-plugin.json</c>, UTF-8
/// encoded, after the top-level members <see cref="SignatureMember"/>, <see cref="BuildsMember"/> and
/// <see cref="DeclaredDigestMember"/> are removed. Each build is covered by its own build digest and carries its own
/// signature and declared manifest digest, so adding a build never invalidates another one. Member names are ordered by
/// UTF-16 code units. A number must be an integer within ±2^53 written without a fraction or an exponent: the ECMAScript
/// number formatting JCS requires for other numbers is not implemented, and such a manifest is refused with a message
/// that says what to change. A duplicate member name is refused.
/// </remarks>
public static partial class PluginManifestDigest
{
    /// <summary>The top-level member that holds a flat manifest's signature.</summary>
    public const string SignatureMember = "signature";

    /// <summary>The member that lists the builds, with their signatures.</summary>
    public const string BuildsMember = "builds";

    /// <summary>The member, in a build or at the top level of a flat manifest, that declares the manifest digest the signer computed.</summary>
    public const string DeclaredDigestMember = "manifestSha256";

    private const long MaxSafeInteger = 9007199254740991;

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    [GeneratedRegex(@"^(0|-?[1-9][0-9]*)\z")]
    private static partial Regex IntegerLexeme();

    /// <summary>Computes the manifest digest.</summary>
    /// <param name="manifestJson">The text of <c>reeve-plugin.json</c>.</param>
    /// <exception cref="PluginManifestDigestException">The text is not a JSON object, holds a duplicate member name, or holds a number that is not an integer within ±2^53.</exception>
    public static string Compute(string manifestJson) =>
        Convert.ToHexString(SHA256.HashData(Canonicalize(manifestJson))).ToLowerInvariant();

    /// <summary>The canonical UTF-8 bytes the digest is computed over.</summary>
    /// <param name="manifestJson">The text of <c>reeve-plugin.json</c>.</param>
    /// <exception cref="PluginManifestDigestException">The text is not a JSON object, holds a duplicate member name, or holds a number that is not an integer within ±2^53.</exception>
    public static byte[] Canonicalize(string manifestJson)
    {
        ArgumentNullException.ThrowIfNull(manifestJson);
        try
        {
            using var document = JsonDocument.Parse(manifestJson, new JsonDocumentOptions { MaxDepth = 64 });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new PluginManifestDigestException("The manifest must be a JSON object.");
            var text = new StringBuilder();
            WriteObject(text, document.RootElement, "$", topLevel: true);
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

    private static void WriteValue(StringBuilder text, JsonElement value, string path)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                WriteObject(text, value, path, topLevel: false);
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

    private static void WriteObject(StringBuilder text, JsonElement value, string path, bool topLevel)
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
            if (topLevel && name is SignatureMember or BuildsMember or DeclaredDigestMember)
                continue;
            if (!first) text.Append(',');
            first = false;
            WriteString(text, name);
            text.Append(':');
            WriteValue(text, member, $"{path}.{name}");
        }
        text.Append('}');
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
