namespace Reeve.Contracts.Scenes;

/// <summary>A scene at list weight.</summary>
public sealed record SceneSummary
{
    /// <summary>The scene id.</summary>
    public required Guid Id { get; init; }

    /// <summary>The name of the scene.</summary>
    public required string Name { get; init; }

    /// <summary>What the scene does, or null.</summary>
    public required string? Description { get; init; }

    /// <summary>Whether the scene can be activated.</summary>
    public required bool IsEnabled { get; init; }

    /// <summary>How many device actions the scene has.</summary>
    public required int ActionCount { get; init; }

    /// <summary>When the scene was last activated, or null.</summary>
    public required DateTimeOffset? LastActivatedAtUtc { get; init; }

    /// <summary>When the scene was created.</summary>
    public required DateTimeOffset CreatedAtUtc { get; init; }

    /// <summary>When the scene was last changed.</summary>
    public required DateTimeOffset UpdatedAtUtc { get; init; }

    /// <summary>How many findings the device model holds against the scene's actions.</summary>
    public required int ModelFindingCount { get; init; }

    /// <summary>How many warnings the device model holds against the scene's actions.</summary>
    public required int ModelWarningCount { get; init; }

    /// <summary>Actions whose device no longer exists; they stay on the scene and are skipped on activation.</summary>
    public required int MissingDeviceActionCount { get; init; }
}

/// <summary>A scene with its device actions.</summary>
public sealed record SceneDetail
{
    /// <summary>The scene id.</summary>
    public required Guid Id { get; init; }

    /// <summary>The name of the scene.</summary>
    public required string Name { get; init; }

    /// <summary>What the scene does, or null.</summary>
    public required string? Description { get; init; }

    /// <summary>Whether the scene can be activated.</summary>
    public required bool IsEnabled { get; init; }

    /// <summary>Whether the scene runs without checking its executor's permissions.</summary>
    public required bool BypassExecutorPermissions { get; init; }

    /// <summary>When the scene was last activated, or null.</summary>
    public required DateTimeOffset? LastActivatedAtUtc { get; init; }

    /// <summary>When the scene was created.</summary>
    public required DateTimeOffset CreatedAtUtc { get; init; }

    /// <summary>When the scene was last changed.</summary>
    public required DateTimeOffset UpdatedAtUtc { get; init; }

    /// <summary>The device actions of the scene.</summary>
    public required IReadOnlyCollection<SceneAction> Actions { get; init; }

    /// <summary>How many findings the device model holds against the scene's actions.</summary>
    public required int ModelFindingCount { get; init; }

    /// <summary>How many warnings the device model holds against the scene's actions.</summary>
    public required int ModelWarningCount { get; init; }
}

/// <summary>One per-device target action of a scene. <see cref="CapabilityKey"/> is the canonical capability key,
/// never a vendor key; <see cref="TargetValueJson"/> is the kind-tagged canonical command value applied on
/// activation.</summary>
public sealed record SceneAction
{
    /// <summary>The action id.</summary>
    public required Guid Id { get; init; }

    /// <summary>The scene the action belongs to.</summary>
    public required Guid SceneId { get; init; }

    /// <summary>The device the action targets.</summary>
    public required Guid DeviceId { get; init; }

    /// <summary>The name of the target device, or null when it is unknown.</summary>
    public required string? DeviceFriendlyName { get; init; }

    /// <summary>The canonical capability key the action sets.</summary>
    public required string CapabilityKey { get; init; }

    /// <summary>The target value as JSON.</summary>
    public required string TargetValueJson { get; init; }

    /// <summary>When the action was created.</summary>
    public required DateTimeOffset CreatedAtUtc { get; init; }

    /// <summary>True when the device was removed; the action is kept so the scene shows what it lost.</summary>
    public required bool DeviceMissing { get; init; }
}

/// <summary>The result of activating a scene: how many device actions were delivered and which were skipped. A single
/// malformed or rejected action does not abort the rest of the scene.</summary>
public sealed record SceneActivation
{
    /// <summary>How many actions were delivered to their devices.</summary>
    public required int DispatchedActionCount { get; init; }

    /// <summary>The actions that were skipped.</summary>
    public required IReadOnlyCollection<SceneActionSkip> SkippedActions { get; init; }
}

/// <summary>A scene action skipped during an activation.</summary>
public sealed record SceneActionSkip
{
    /// <summary>The device the action targets.</summary>
    public required Guid DeviceId { get; init; }

    /// <summary>The canonical capability key the action sets.</summary>
    public required string CapabilityKey { get; init; }

    /// <summary>Why the action was skipped.</summary>
    public required SceneActionSkipReason Reason { get; init; }

    /// <summary>The detail the plugin or the host gave, or null.</summary>
    public required string? Detail { get; init; }

    /// <summary>The named target code when the target was refused, else null.</summary>
    public required string? Code { get; init; }
}
