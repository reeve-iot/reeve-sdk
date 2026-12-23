using System.Text.Json;
using Reeve.Contracts.Automations;
using Reeve.PluginAbstractions;
using Reeve.PluginAbstractions.Cluster;

namespace Reeve.PluginNative;

/// <summary>A failure, the JSON of <c>reeve_last_error</c> and of <c>error_json</c>.</summary>
/// <param name="Code">What went wrong, for programs: one of <see cref="NativeErrorCodes"/> or a code of the plugin's own.</param>
/// <param name="Message">What went wrong, for people.</param>
/// <param name="Details">More about it; which record it is depends on the code.</param>
public sealed record NativeError(string Code, string Message, JsonElement? Details = null);

/// <summary>What the functions of the library return.</summary>
public static class NativeStatus
{
    /// <summary>Done.</summary>
    public const int Ok = 0;

    /// <summary>A pointer is NULL, a text is not UTF-8 or a number is out of range.</summary>
    public const int InvalidArgument = -1;

    /// <summary>A text is not JSON or lacks a required member.</summary>
    public const int InvalidJson = -2;

    /// <summary>The <c>reeve_host</c> is no longer alive, or the plugin already runs.</summary>
    public const int InvalidState = -3;

    /// <summary>The host answered with a failure.</summary>
    public const int Failed = -4;

    /// <summary>The library itself failed.</summary>
    public const int Internal = -100;
}

/// <summary>The codes of failures that the library and the host give.</summary>
public static class NativeErrorCodes
{
    /// <summary>A pointer is NULL, a text is not UTF-8, a number is out of range, or the host refuses a value of the request.</summary>
    public const string InvalidArgument = "INVALID_ARGUMENT";

    /// <summary>A text is not JSON or lacks a required member.</summary>
    public const string InvalidJson = "INVALID_JSON";

    /// <summary>The <c>reeve_host</c> is no longer alive, or the plugin already runs.</summary>
    public const string InvalidState = "INVALID_STATE";

    /// <summary>The host cannot do it as things are, for example because the device, scene or workflow does not exist or the
    /// device is offline.</summary>
    public const string InvalidOperation = "INVALID_OPERATION";

    /// <summary>The library itself failed.</summary>
    public const string Internal = "INTERNAL";

    /// <summary>The library does not know the operation.</summary>
    public const string OperationUnknown = "OPERATION_UNKNOWN";

    /// <summary>The operation does not go with this kind of <c>reeve_host</c>.</summary>
    public const string WrongScope = "WRONG_SCOPE";

    /// <summary>The caller gave up, or the call that the <c>reeve_host</c> belongs to was given up.</summary>
    public const string Cancelled = "CANCELLED";

    /// <summary>No answer came in time.</summary>
    public const string Timeout = "TIMEOUT";

    /// <summary>The operation is not supported here. A plugin uses it too, for example for a command it does not know.</summary>
    public const string NotSupported = "NOT_SUPPORTED";

    /// <summary>The operation failed for a reason of its own.</summary>
    public const string Failed = "FAILED";

    /// <summary>The plugin was not given the permission; <see cref="PermissionDeniedDetails"/>.</summary>
    public const string PermissionDenied = "PERMISSION_DENIED";

    /// <summary>The service does not exist for the caller; <c>host.info</c> lists those that do.</summary>
    public const string ServiceUnavailable = "SERVICE_UNAVAILABLE";

    /// <summary>A limit of the host was reached; <see cref="LimitReachedDetails"/>.</summary>
    public const string LimitReached = "LIMIT_REACHED";

    /// <summary><c>data.unprotect</c> got bytes that <c>data.protect</c> of the same instance did not make.</summary>
    public const string CryptographyFailed = "CRYPTOGRAPHY_FAILED";

    /// <summary>The object storage is being moved; try again later.</summary>
    public const string StorageMigrating = "STORAGE_MIGRATING";

    /// <summary>The host closed the handle of a read, write or list, for example because it was unused for two minutes; do the
    /// transfer again.</summary>
    public const string StorageHandleClosed = "STORAGE_HANDLE_CLOSED";

    /// <summary>The object storage does not answer.</summary>
    public const string StorageUnavailable = "STORAGE_UNAVAILABLE";

    /// <summary>No running instance of the other plugin takes calls.</summary>
    public const string PeerNotAvailable = "PEER_NOT_AVAILABLE";

    /// <summary>Several instances of the other plugin take calls and the request names none; <see cref="PeerAmbiguousDetails"/>.</summary>
    public const string PeerAmbiguous = "PEER_AMBIGUOUS";

    /// <summary>The other plugin answered with a failure.</summary>
    public const string PeerFailed = "PEER_FAILED";

    /// <summary>No replica ran the call for the connection; it is safe to retry. <see cref="ConnectionUnavailableDetails"/>.</summary>
    public const string ConnectionUnavailable = "CONNECTION_UNAVAILABLE";

    /// <summary>The replica that holds the connection did not answer; the call may have run.</summary>
    public const string ConnectionUnconfirmed = "CONNECTION_UNCONFIRMED";

    /// <summary>The replica that holds the connection answered with a failure; <see cref="ConnectionFailedDetails"/>.</summary>
    public const string ConnectionFailed = "CONNECTION_FAILED";

    /// <summary>The workflow was not started; <see cref="WorkflowRefusedDetails"/>.</summary>
    public const string WorkflowRefused = "WORKFLOW_REFUSED";

    /// <summary>The workflow waits for something and goes on by itself, so it gives no outputs; <see cref="WorkflowParkedDetails"/>.</summary>
    public const string WorkflowParked = "WORKFLOW_PARKED";
}

/// <summary>Why a block failed.</summary>
public enum BlockFailureKind
{
    /// <summary>A failure without a kind.</summary>
    Other,

    /// <summary>A failure with a code that a workflow can match, in <see cref="BlockFailureDetails.WorkflowCode"/>.</summary>
    Coded,

    /// <summary>An HTTP request failed.</summary>
    Http,

    /// <summary>The block's own work was cancelled or timed out, not the run.</summary>
    TaskCancelled,
}

/// <summary>The details of a failed <c>block.execute</c> or <c>block.secret</c>.</summary>
public sealed record BlockFailureDetails
{
    /// <summary>The kind of failure.</summary>
    public BlockFailureKind Kind { get; init; }

    /// <summary>The code a workflow matches in its error handling.</summary>
    public string? WorkflowCode { get; init; }

    /// <summary>The type of the error in the plugin's language.</summary>
    public string? ExceptionType { get; init; }

    /// <summary>The output whose value cannot be written as JSON. Set it for that failure only: the workflow then gets the code
    /// <c>block-output-type-mismatch</c>, and <see cref="WorkflowCode"/> is not used.</summary>
    public string? Output { get; init; }
}

/// <summary>The details of <see cref="NativeErrorCodes.PermissionDenied"/>.</summary>
/// <param name="Permission">The permission that is missing.</param>
/// <param name="Detail">What it was needed for.</param>
public sealed record PermissionDeniedDetails(string Permission, string? Detail = null);

/// <summary>The details of <see cref="NativeErrorCodes.LimitReached"/>.</summary>
/// <param name="Resource">What there is too much of.</param>
/// <param name="Limit">How much there may be.</param>
public sealed record LimitReachedDetails(string Resource, int Limit);

/// <summary>The details of <see cref="NativeErrorCodes.PeerAmbiguous"/>.</summary>
/// <param name="PluginTypeId">The other plugin.</param>
/// <param name="MatchCount">How many of its instances take calls.</param>
public sealed record PeerAmbiguousDetails(string PluginTypeId, int MatchCount);

/// <summary>The details of <see cref="NativeErrorCodes.ConnectionUnavailable"/>.</summary>
/// <param name="ResourceId">The connection.</param>
/// <param name="Reason">Why no replica ran the call.</param>
public sealed record ConnectionUnavailableDetails(string ResourceId, PluginHolderUnavailableReason Reason);

/// <summary>The details of <see cref="NativeErrorCodes.ConnectionFailed"/>.</summary>
/// <param name="ResourceId">The connection.</param>
/// <param name="ReasonCode">The code the holder answered with.</param>
public sealed record ConnectionFailedDetails(string ResourceId, string ReasonCode);

/// <summary>The details of <see cref="NativeErrorCodes.WorkflowRefused"/>.</summary>
/// <param name="WorkflowId">The workflow.</param>
/// <param name="Reason">Why it was not started.</param>
/// <param name="Version">The version that does not compile, when that is the reason.</param>
public sealed record WorkflowRefusedDetails(
    Guid WorkflowId, WorkflowStartRefusalReason Reason, WorkflowRefusedVersion? Version = null);

/// <summary>A workflow version that cannot run.</summary>
/// <param name="WorkflowId">The workflow of the version; another one than was triggered when a sub-workflow is at fault.</param>
/// <param name="VersionId">The version.</param>
/// <param name="Problems">Why it does not compile.</param>
public sealed record WorkflowRefusedVersion(
    Guid WorkflowId, Guid VersionId, IReadOnlyList<WorkflowCompilationDiagnostic> Problems);

/// <summary>The details of <see cref="NativeErrorCodes.WorkflowParked"/>.</summary>
/// <param name="WorkflowId">The workflow.</param>
/// <param name="ExecutionId">Its run, which goes on by itself.</param>
public sealed record WorkflowParkedDetails(Guid WorkflowId, Guid ExecutionId);
