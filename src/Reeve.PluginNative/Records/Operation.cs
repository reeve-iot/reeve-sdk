using System.Text.Json;

namespace Reeve.PluginNative;

/// <summary>Takes a problem back.</summary>
/// <param name="Code">The code it was raised with.</param>
/// <param name="Subject">The subject it was raised with.</param>
public sealed record IssueClearRequest(string Code, string? Subject = null);

/// <summary>An entry for the audit log.</summary>
/// <param name="Action">What was done.</param>
/// <param name="EntityType">What kind of thing it was done to.</param>
/// <param name="EntityId">Which one.</param>
/// <param name="ActorUserId">Who did it.</param>
/// <param name="Metadata">More about it.</param>
public sealed record AuditWriteRequest(
    string Action, string EntityType, Guid? EntityId = null, Guid? ActorUserId = null, JsonElement? Metadata = null);

/// <summary>Measurements for the host's metrics.</summary>
/// <param name="Meters">The measurements since the last report, by meter.</param>
public sealed record MetricsReportRequest(IReadOnlyList<MetricMeter> Meters);

/// <summary>A meter: a named group of instruments.</summary>
/// <param name="Name">The name; it begins with <c>Reeve.Plugins.</c>.</param>
/// <param name="Instruments">Its instruments.</param>
public sealed record MetricMeter(string Name, IReadOnlyList<MetricInstrument> Instruments)
{
    /// <summary>The version of the code that measures.</summary>
    public string? Version { get; init; }

    /// <summary>Tags that all its measurements carry.</summary>
    public IReadOnlyDictionary<string, JsonElement>? Tags { get; init; }
}

/// <summary>What an instrument measures.</summary>
public enum MetricInstrumentKind
{
    /// <summary>A sum that only grows; a point adds to it.</summary>
    Counter,

    /// <summary>A sum that grows and shrinks; a point adds to it.</summary>
    UpDownCounter,

    /// <summary>A distribution; a point is one measured value.</summary>
    Histogram,

    /// <summary>A current value; a point replaces it.</summary>
    Gauge,

    /// <summary>A sum that only grows; a point gives the sum so far.</summary>
    ObservableCounter,

    /// <summary>A sum that grows and shrinks; a point gives the sum so far.</summary>
    ObservableUpDownCounter,

    /// <summary>A current value; a point replaces it.</summary>
    ObservableGauge,
}

/// <summary>An instrument with its measurements.</summary>
/// <param name="Name">The name.</param>
/// <param name="Kind">What it measures.</param>
/// <param name="Points">The measurements.</param>
public sealed record MetricInstrument(string Name, MetricInstrumentKind Kind, IReadOnlyList<MetricPoint> Points)
{
    /// <summary>Whether it measures whole numbers.</summary>
    public bool Integral { get; init; }

    /// <summary>The unit, for example <c>ms</c>.</summary>
    public string? Unit { get; init; }

    /// <summary>What it means, for people.</summary>
    public string? Description { get; init; }

    /// <summary>Tags that all its measurements carry.</summary>
    public IReadOnlyDictionary<string, JsonElement>? Tags { get; init; }

    /// <summary>The bounds of the buckets of a <see cref="MetricInstrumentKind.Histogram"/>.</summary>
    public IReadOnlyList<double>? BucketBoundaries { get; init; }
}

/// <summary>A measurement.</summary>
/// <param name="Value">The value; whole numbers are exact up to 2^53.</param>
/// <param name="Tags">Its tags.</param>
public sealed record MetricPoint(double Value, IReadOnlyDictionary<string, JsonElement>? Tags = null);

/// <summary>The SOCKS5 proxy with user name and password that connections to the outside go through. Give it the name of the
/// target and not its address, since the permission is by name; its answer 2 means that the plugin was not given the host. The
/// address can change: ask again after a connection to the proxy failed.</summary>
/// <param name="Host">Its host.</param>
/// <param name="Port">Its port.</param>
/// <param name="Username">The user name for it.</param>
/// <param name="Password">The password for it.</param>
/// <param name="ConnectTimeoutMs">How long to wait for a connection, in milliseconds.</param>
/// <param name="MaxResponseBytes">The largest answer to read into memory.</param>
public sealed record EgressProxyResponse(
    string Host, int Port, string Username, string Password, int ConnectTimeoutMs, long MaxResponseBytes);

/// <summary>The certificate authorities the home trusts besides the public ones.</summary>
/// <param name="CertificatesPem">The certificates in PEM, one after another; empty when there are none.</param>
public sealed record TlsTrustResponse(string CertificatesPem);

/// <summary>A server whose certificate was accepted.</summary>
/// <param name="Host">Its host.</param>
/// <param name="Port">Its port.</param>
public sealed record TlsAcceptedRequest(string Host, int Port);

/// <summary>What is wrong with a server certificate.</summary>
public enum TlsProblem
{
    /// <summary>The server sent none.</summary>
    NotAvailable,

    /// <summary>It is for another host.</summary>
    NameMismatch,

    /// <summary>No trusted authority issued it, or its chain is broken.</summary>
    ChainErrors,
}

/// <summary>A server whose certificate was refused.</summary>
/// <param name="Host">Its host.</param>
/// <param name="Port">Its port.</param>
/// <param name="Problems">What is wrong.</param>
/// <param name="Issuer">Who issued the certificate.</param>
public sealed record TlsRejectedRequest(string Host, int Port, IReadOnlyList<TlsProblem> Problems, string Issuer)
{
    /// <summary>What is wrong with the chain, in the words of the TLS library.</summary>
    public IReadOnlyList<string>? ChainStatus { get; init; }

    /// <summary>Whom the certificate is for.</summary>
    public string? Subject { get; init; }

    /// <summary>Since when it is valid.</summary>
    public DateTimeOffset? NotBefore { get; init; }

    /// <summary>Until when it is valid.</summary>
    public DateTimeOffset? NotAfter { get; init; }

    /// <summary>The SHA-256 of the certificate in hexadecimal digits.</summary>
    public string? ThumbprintSha256 { get; init; }
}
