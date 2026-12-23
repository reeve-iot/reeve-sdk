using System.Text.Json;
using Reeve.Contracts.Devices;
using Reeve.Contracts.Household;
using Reeve.Contracts.Scenes;
using Reeve.PluginAbstractions;
using ReeveWorkflow.Abstractions;

namespace Reeve.PluginNative;

/// <summary>Asks for the recent measurements and state changes of a device.</summary>
/// <param name="DeviceId">The device.</param>
/// <param name="Filter">What and how much; the most recent ones when left out.</param>
public sealed record DeviceHistoryRequest(Guid DeviceId, DeviceHistoryFilter? Filter = null);

/// <summary>Names a scene.</summary>
/// <param name="SceneId">The scene.</param>
public sealed record SceneIdRequest(Guid SceneId);

/// <summary>Scenes in short.</summary>
/// <param name="Scenes">The scenes.</param>
public sealed record SceneListResponse(IReadOnlyList<SceneSummary> Scenes);

/// <summary>Names a workflow.</summary>
/// <param name="WorkflowId">The workflow.</param>
public sealed record WorkflowIdRequest(Guid WorkflowId);

/// <summary>Workflows in short.</summary>
/// <param name="Workflows">The workflows.</param>
public sealed record WorkflowListResponse(IReadOnlyList<WorkflowSummaryResponse> Workflows);

/// <summary>Runs another workflow.</summary>
/// <param name="WorkflowId">The workflow.</param>
/// <param name="Inputs">The values of its inputs by name.</param>
public sealed record WorkflowTriggerRequest(Guid WorkflowId, IReadOnlyDictionary<string, JsonElement>? Inputs = null);

/// <summary>What the workflow gave.</summary>
/// <param name="Outputs">The values of its outputs by name.</param>
public sealed record WorkflowTriggerResponse(IReadOnlyDictionary<string, JsonElement> Outputs);

/// <summary>Names a helper.</summary>
/// <param name="HelperId">The helper.</param>
public sealed record HelperIdRequest(Guid HelperId);

/// <summary>A helper.</summary>
/// <param name="Helper">The helper; left out when there is none.</param>
public sealed record HelperGetResponse(ScriptHelperValue? Helper = null);

/// <summary>Asks for the helpers.</summary>
/// <param name="AttachedToLogicalDeviceId">Only those of this device; all when left out.</param>
public sealed record HelperListRequest(Guid? AttachedToLogicalDeviceId = null);

/// <summary>Helpers.</summary>
/// <param name="Helpers">The helpers.</param>
public sealed record HelperListResponse(IReadOnlyList<ScriptHelperValue> Helpers);

/// <summary>Sets a helper.</summary>
/// <param name="HelperId">The helper.</param>
/// <param name="ValueJson">The value, a JSON text.</param>
public sealed record HelperSetRequest(Guid HelperId, string ValueJson);

/// <summary>Adds to a counter.</summary>
/// <param name="HelperId">The helper.</param>
/// <param name="Delta">What to add; may be negative.</param>
public sealed record HelperIncrementRequest(Guid HelperId, long Delta);

/// <summary>The rooms.</summary>
/// <param name="Rooms">The rooms.</param>
public sealed record RoomListResponse(IReadOnlyList<Room> Rooms);

/// <summary>The host's time.</summary>
/// <param name="UtcNow">The time.</param>
public sealed record ClockResponse(DateTimeOffset UtcNow);

/// <summary>Asks whether a block may call an address.</summary>
/// <param name="Url">The address.</param>
public sealed record HttpCheckRequest(Uri Url);

/// <summary>Whether a block may call the address.</summary>
/// <param name="Allowed">Whether it may.</param>
/// <param name="Reason">Why not.</param>
public sealed record HttpCheckResponse(bool Allowed, string? Reason = null);
