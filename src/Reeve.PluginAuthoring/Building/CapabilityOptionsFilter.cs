using Reeve.Contracts.Devices.Canonical;

namespace Reeve.PluginAuthoring.Building;

internal static class CapabilityOptionsFilter
{
    public static IReadOnlyList<CapabilityOption>? Apply(
        string key,
        IReadOnlyCollection<string> allowedTokens,
        IEnumerable<CapabilityOption> options,
        ICollection<string> reasons)
    {
        var allowed = new HashSet<string>(allowedTokens, StringComparer.Ordinal);
        var vocabulary = CanonicalOptionSemantics.For(key) is { } declared
            ? new HashSet<string>(declared, StringComparer.Ordinal)
            : null;

        var kept = new List<CapabilityOption>();
        var seenTokens = new HashSet<string>(StringComparer.Ordinal);
        foreach (var option in options)
        {
            if (KeptOption(option, allowed, seenTokens, vocabulary, reasons) is { } keptOption)
            {
                kept.Add(keptOption);
            }
        }

        kept = WithoutRepeatedSourceIds(kept, reasons);
        kept.RemoveAll(o => o.SourceId is null && o.Semantics is null);
        return kept.Count > 0 ? kept : null;
    }

    private static CapabilityOption? KeptOption(
        CapabilityOption? option,
        HashSet<string> allowed,
        HashSet<string> seenTokens,
        HashSet<string>? vocabulary,
        ICollection<string> reasons)
    {
        if (option is null || option.Token is null)
        {
            reasons.Add(option is null ? "a null option" : "a null option token");
            return null;
        }

        if (string.IsNullOrWhiteSpace(option.Token))
        {
            return null;
        }

        if (!allowed.Contains(option.Token))
        {
            reasons.Add($"option '{option.Token}' names no offered token");
            return null;
        }

        if (!seenTokens.Add(option.Token))
        {
            reasons.Add($"option '{option.Token}' is repeated");
            return null;
        }

        var sourceId = option.SourceId;
        if (sourceId is not null && string.IsNullOrWhiteSpace(sourceId))
        {
            reasons.Add($"option '{option.Token}' has a blank source id");
            sourceId = null;
        }

        return option with { SourceId = sourceId, Semantics = KeptSemantics(option, vocabulary, reasons) };
    }

    private static List<CapabilityOption> WithoutRepeatedSourceIds(
        List<CapabilityOption> kept, ICollection<string> reasons)
    {
        var repeatedIds = kept
            .Where(o => o.SourceId is not null)
            .GroupBy(o => o.SourceId!, StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToArray();
        if (repeatedIds.Length == 0)
        {
            return kept;
        }

        reasons.Add($"source ids repeated ({string.Join(", ", repeatedIds)}), so none is trusted");
        return kept.Select(o => o with { SourceId = null }).ToList();
    }

    private static List<string>? KeptSemantics(
        CapabilityOption option, HashSet<string>? vocabulary, ICollection<string> reasons)
    {
        if (option.Semantics is null)
        {
            return null;
        }

        var result = new List<string>();
        foreach (var token in option.Semantics)
        {
            if (token is null || vocabulary is null || !vocabulary.Contains(token))
            {
                reasons.Add($"option '{option.Token}' meaning '{token}' is not in this capability's vocabulary");
                continue;
            }

            if (!result.Contains(token, StringComparer.Ordinal))
            {
                result.Add(token);
            }
        }

        return result.Count > 0 ? result : null;
    }
}
