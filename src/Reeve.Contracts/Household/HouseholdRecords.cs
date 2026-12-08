namespace Reeve.Contracts.Household;

/// <summary>A room of the home.</summary>
public sealed record Room
{
    /// <summary>The room id.</summary>
    public required Guid Id { get; init; }

    /// <summary>The name of the room.</summary>
    public required string Name { get; init; }

    /// <summary>How many devices the room holds.</summary>
    public required int DeviceCount { get; init; }

    /// <summary>How many utility meters the room holds.</summary>
    public required int UtilityMeterCount { get; init; }
}

/// <summary>The household's home. <see cref="Latitude"/> and <see cref="Longitude"/> are both null while the home has no
/// location.</summary>
public sealed record Home
{
    /// <summary>The home id.</summary>
    public required Guid Id { get; init; }

    /// <summary>The name of the home.</summary>
    public required string Name { get; init; }

    /// <summary>The latitude of the home, or null.</summary>
    public required double? Latitude { get; init; }

    /// <summary>The longitude of the home, or null.</summary>
    public required double? Longitude { get; init; }

    /// <summary>The radius around the home that counts as at home, in meters.</summary>
    public required double RadiusMeters { get; init; }

    /// <summary>The IANA time zone id of the home.</summary>
    public required string TimeZoneId { get; init; }

    /// <summary>When the home was created.</summary>
    public required DateTimeOffset CreatedAtUtc { get; init; }

    /// <summary>The BCP-47 locale, or null until the first onboarding completes.</summary>
    public required string? Locale { get; init; }

    /// <summary>The ISO 4217 currency, or null until the first onboarding completes.</summary>
    public required string? Currency { get; init; }

    /// <summary>Mirrors the <c>BabyMonitor:Enabled</c> deployment option: whether the host offers the baby monitor.</summary>
    public required bool BabyMonitorEnabled { get; init; }

    /// <summary>Whether the home has a location.</summary>
    public required bool HasLocation { get; init; }
}
