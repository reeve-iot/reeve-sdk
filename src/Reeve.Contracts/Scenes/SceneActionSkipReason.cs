using System.Text.Json.Serialization;

namespace Reeve.Contracts.Scenes;

/// <summary>The reason a scene action could not be applied during an activation.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SceneActionSkipReason>))]
public enum SceneActionSkipReason
{
    /// <summary>The stored canonical value JSON was missing, malformed, or carried no resolvable or kind-consistent value.</summary>
    UnparseableValue,

    /// <summary>The canonical command was rejected by per-instance descriptor or catalog validation.</summary>
    ValidationRejected,

    /// <summary>The target device's plugin has not been migrated to the canonical (typed) command path.</summary>
    TypedCommandsNotSupported,

    /// <summary>The target device no longer exists.</summary>
    DeviceNotFound,

    /// <summary>The activating user is not allowed to command the target device.</summary>
    DeviceAccessDenied,

    /// <summary>The target device's plugin did not answer the command in time.</summary>
    DeviceTimeout,

    /// <summary>The target device has no active source, so nothing was sent.</summary>
    DeviceOffline,

    /// <summary>The target device's plugin reported that the command failed and was not carried out.</summary>
    CommandFailed,
}
