namespace Reeve.PluginPackaging;

public readonly record struct SemVer(int Major, int Minor, int Patch, string? Prerelease = null)
    : IComparable<SemVer>
{
    public static bool TryParse(string? value, out SemVer version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(value)) return false;

        var trimmed = value.Trim();
        if (trimmed.Length > 0 && (trimmed[0] is 'v' or 'V')) trimmed = trimmed[1..];

        var plus = trimmed.IndexOf('+');
        if (plus >= 0) trimmed = trimmed[..plus];

        string? prerelease = null;
        var dash = trimmed.IndexOf('-');
        if (dash >= 0)
        {
            prerelease = trimmed[(dash + 1)..];
            trimmed = trimmed[..dash];
            if (string.IsNullOrEmpty(prerelease)) prerelease = null;
        }

        if (!TryParseCore(trimmed, out var major, out var minor, out var patch)) return false;

        version = new SemVer(major, minor, patch, prerelease);
        return true;
    }

    private static bool TryParseCore(string core, out int major, out int minor, out int patch)
    {
        major = minor = patch = 0;
        var parts = core.Split('.');
        return parts.Length is not (0 or > 3)
            && TryParseComponent(parts[0], out major)
            && (parts.Length < 2 || TryParseComponent(parts[1], out minor))
            && (parts.Length < 3 || TryParseComponent(parts[2], out patch));
    }

    private static bool TryParseComponent(string text, out int component) =>
        int.TryParse(text, out component) && component >= 0;

    public int CompareTo(SemVer other)
    {
        var c = Major.CompareTo(other.Major);
        if (c != 0) return c;
        c = Minor.CompareTo(other.Minor);
        if (c != 0) return c;
        c = Patch.CompareTo(other.Patch);
        if (c != 0) return c;

        var leftPre = string.IsNullOrEmpty(Prerelease);
        var rightPre = string.IsNullOrEmpty(other.Prerelease);
        if (leftPre && rightPre) return 0;
        if (leftPre) return 1;
        if (rightPre) return -1;
        return string.CompareOrdinal(Prerelease, other.Prerelease);
    }

    public static bool operator <(SemVer left, SemVer right) => left.CompareTo(right) < 0;
    public static bool operator >(SemVer left, SemVer right) => left.CompareTo(right) > 0;
    public static bool operator <=(SemVer left, SemVer right) => left.CompareTo(right) <= 0;
    public static bool operator >=(SemVer left, SemVer right) => left.CompareTo(right) >= 0;

    public override string ToString()
    {
        var core = $"{Major}.{Minor}.{Patch}";
        return string.IsNullOrEmpty(Prerelease) ? core : $"{core}-{Prerelease}";
    }
}
