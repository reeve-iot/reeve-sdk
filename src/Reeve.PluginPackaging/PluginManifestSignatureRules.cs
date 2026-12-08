using System.Text.RegularExpressions;

namespace Reeve.PluginPackaging;

public static partial class PluginManifestSignatureRules
{
    [GeneratedRegex(@"^[A-Za-z0-9+/]+={0,2}\z", RegexOptions.None)]
    private static partial Regex Base64Regex();

    public static IReadOnlyList<string> ValidateSignatureFields(string? signature, string? signedBy)
    {
        var errors = new List<string>();

        if (signature != null)
        {
            if (!Base64Regex().IsMatch(signature))
                errors.Add("'signature' is not valid base64 (no whitespace or newlines allowed, also not around it).");
            else if (signature.Length != PluginSignatureVerifier.SignatureBase64Length)
                errors.Add($"'signature' base64 length must be {PluginSignatureVerifier.SignatureBase64Length} characters (an ML-DSA-65 signature of {PluginSignatureVerifier.SignatureLength} bytes). Got {signature.Length}.");
        }

        if (signedBy != null && signedBy.Length > 200)
            errors.Add("'signedBy' must not exceed 200 characters.");

        return errors;
    }
}
