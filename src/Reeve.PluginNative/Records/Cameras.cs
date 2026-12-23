using Reeve.PluginAbstractions.Cameras;

namespace Reeve.PluginNative;

/// <summary>Names a camera.</summary>
/// <param name="SourceId">The id the plugin gave the camera.</param>
public sealed record CameraSourceRequest(string SourceId);

/// <summary>Where the host reads a camera's pictures and streams.</summary>
/// <param name="Origin">The place; left out when the camera has none.</param>
public sealed record CameraMediaOriginResponse(CameraOrigin? Origin = null);

/// <summary>The place of a camera's pictures and streams. Each path begins with <c>/</c> and stays within <see cref="BaseUri"/>.</summary>
/// <param name="BaseUri">The server.</param>
public sealed record CameraOrigin(Uri BaseUri)
{
    /// <summary>The path of the current picture.</summary>
    public string? SnapshotPath { get; init; }

    /// <summary>The path of the live stream for browsers.</summary>
    public string? MseStreamPath { get; init; }

    /// <summary>Headers to send along.</summary>
    public IReadOnlyDictionary<string, string>? Headers { get; init; }

    /// <summary>The path of an event's picture, with <c>{eventId}</c> in it.</summary>
    public string? EventSnapshotPathTemplate { get; init; }

    /// <summary>The path of an event's clip, with <c>{eventId}</c> in it.</summary>
    public string? EventClipPathTemplate { get; init; }
}

/// <summary>How the media plane takes a camera's stream in.</summary>
/// <param name="Ingest">The way; left out when it does not.</param>
public sealed record CameraPlaneIngestResponse(CameraIngest? Ingest = null);

/// <summary>A way to take a camera's stream in.</summary>
/// <param name="Kind">Whether the media plane pulls it from <see cref="Address"/> or a WebRTC session brings it.</param>
public sealed record CameraIngest(CameraPlaneIngestKind Kind)
{
    /// <summary>The address of the stream, for <see cref="CameraPlaneIngestKind.Pull"/>.</summary>
    public Uri? Address { get; init; }

    /// <summary>The user name for the stream.</summary>
    public string? Username { get; init; }

    /// <summary>The password for the stream.</summary>
    public string? Password { get; init; }
}

/// <summary>Whether a camera takes WebRTC sessions now.</summary>
/// <param name="CanNegotiate">Whether it does.</param>
public sealed record CameraCanNegotiateResponse(bool CanNegotiate);

/// <summary>Opens a WebRTC session.</summary>
/// <param name="SourceId">The id the plugin gave the camera.</param>
/// <param name="SessionId">The id of the session; signals in both directions carry it. <c>camera.signal</c> may use it before this
/// operation is answered.</param>
public sealed record CameraSessionOpenRequest(string SourceId, Guid SessionId);

/// <summary>Whether a session was opened.</summary>
/// <param name="Opened">Whether it was.</param>
/// <param name="Reason">Why not.</param>
/// <param name="Detail">More about why not.</param>
public sealed record CameraSessionOpenResponse(
    bool Opened, CameraEndReason Reason = CameraEndReason.Unknown, string? Detail = null);

/// <summary>A signal of a WebRTC session.</summary>
/// <param name="SessionId">The session.</param>
/// <param name="Signal">The signal.</param>
public sealed record CameraSignalRequest(Guid SessionId, CameraSignal Signal);

/// <summary>Closes a WebRTC session. Sessions that are open when the instance stops are not closed one by one: end them in
/// <c>stop</c>.</summary>
/// <param name="SessionId">The session.</param>
public sealed record CameraSessionCloseRequest(Guid SessionId);
