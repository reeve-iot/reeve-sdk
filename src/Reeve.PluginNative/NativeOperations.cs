using Reeve.Contracts.Automations;
using Reeve.Contracts.Devices;
using Reeve.Contracts.Household;
using Reeve.Contracts.Scenes;
using Reeve.PluginAbstractions;
using Reeve.PluginAbstractions.Configuration;
using Reeve.PluginAbstractions.Onboarding;
using Reeve.PluginAbstractions.Repairs;
using ReeveWorkflow.Abstractions;
using static Reeve.PluginNative.NativeScopes;

namespace Reeve.PluginNative;

/// <summary>Every operation of the native plugin contract.</summary>
public static class NativeOperations
{
    private static readonly List<NativeOperation> List = [];
    private static readonly Lazy<Dictionary<string, NativeOperation>> ByName =
        new(() => List.ToDictionary(operation => operation.Name, StringComparer.Ordinal));

    public static NativeOperation<Empty, HealthReport> HealthGet { get; } =
        Plugin<Empty, HealthReport>("health.get", Instance, "Says how the instance is doing.");

    public static NativeOperation<Empty, MenuGetResponse> MenuGet { get; } =
        Plugin<Empty, MenuGetResponse>("menu.get", Instance, "Lists the views, menu entries and actions of the instance.");

    public static NativeOperation<InputCommandRequest, Empty> InputCommand { get; } =
        Plugin<InputCommandRequest, Empty>("input.command", Instance, "Sends a typed command to a device.");

    public static NativeOperation<InputCommandRawRequest, Empty> InputCommandRaw { get; } =
        Plugin<InputCommandRawRequest, Empty>("input.command_raw", Instance, "Sends a command in the vendor's own words to a device.");

    public static NativeOperation<Empty, Empty> InputResync { get; } =
        Plugin<Empty, Empty>("input.resync", Instance, "Asks the instance to report all its devices and states again.");

    public static NativeOperation<InputRedescribeRequest, InputRedescribeResponse> InputRedescribe { get; } =
        Plugin<InputRedescribeRequest, InputRedescribeResponse>("input.redescribe", Instance, "Asks for a fresh description of one device.");

    public static NativeOperation<InputDescribeRemovalRequest, InputDescribeRemovalResponse> InputDescribeRemoval { get; } =
        Plugin<InputDescribeRemovalRequest, InputDescribeRemovalResponse>("input.describe_removal", Instance, "Says in one sentence what happens on the vendor's side when a device is removed.");

    public static NativeOperation<InputSourcesRemovedRequest, Empty> InputSourcesRemoved { get; } =
        Plugin<InputSourcesRemovedRequest, Empty>("input.sources_removed", Instance, "Tells the instance that devices were removed from the home.");

    public static NativeOperation<BlockExecuteRequest, BlockExecuteResponse> BlockExecute { get; } =
        Plugin<BlockExecuteRequest, BlockExecuteResponse>("block.execute", Run, "Runs a workflow block.");

    public static NativeOperation<AlertSubscribeRequest, Empty> AlertSubscribe { get; } =
        Plugin<AlertSubscribeRequest, Empty>("alert.subscribe", NativeScopes.Type, "Starts an alert subscriber.");

    public static NativeOperation<AlertDeliverRequest, Empty> AlertDeliver { get; } =
        Plugin<AlertDeliverRequest, Empty>("alert.deliver", NativeScopes.Type, "Hands an alert to a subscriber.");

    public static NativeOperation<AlertUnsubscribeRequest, Empty> AlertUnsubscribe { get; } =
        Plugin<AlertUnsubscribeRequest, Empty>("alert.unsubscribe", NativeScopes.Type, "Ends an alert subscriber.");

    public static NativeOperation<Empty, ConfigFlowStep> ConfigFlowStart { get; } =
        Plugin<Empty, ConfigFlowStep>("config_flow.start", NativeScopes.Type, "Gives the first step of the config flow. Its host can only write to the log; ask it while a step is answered.");

    public static NativeOperation<ConfigFlowSubmitRequest, FlowSubmitResponse> ConfigFlowSubmit { get; } =
        Plugin<ConfigFlowSubmitRequest, FlowSubmitResponse>("config_flow.submit", NativeScopes.Type, "Takes the answers to a step of the config flow.");

    public static NativeOperation<ConfigFlowEndedRequest, Empty> ConfigFlowEnded { get; } =
        Plugin<ConfigFlowEndedRequest, Empty>("config_flow.ended", NativeScopes.Type, "Tells that a config flow ended without a result. Its host can only write to the log.");

    public static NativeOperation<RepairFlowStartRequest, ConfigFlowStep> RepairFlowStart { get; } =
        Plugin<RepairFlowStartRequest, ConfigFlowStep>("repair_flow.start", Instance | NativeScopes.Type, "Gives the first step of a repair flow. Without a running instance its host can only write to the log.");

    public static NativeOperation<RepairFlowSubmitRequest, FlowSubmitResponse> RepairFlowSubmit { get; } =
        Plugin<RepairFlowSubmitRequest, FlowSubmitResponse>("repair_flow.submit", Instance | NativeScopes.Type, "Takes the answers to a step of a repair flow.");

    public static NativeOperation<ActionFlowStartRequest, ConfigFlowStep> ActionFlowStart { get; } =
        Plugin<ActionFlowStartRequest, ConfigFlowStep>("action_flow.start", Instance, "Gives the first step of an action of the instance.");

    public static NativeOperation<ActionFlowSubmitRequest, FlowSubmitResponse> ActionFlowSubmit { get; } =
        Plugin<ActionFlowSubmitRequest, FlowSubmitResponse>("action_flow.submit", Instance, "Takes the answers to a step of an action. Its host acts for the flow: connection.* and devices.feed.* need the host of create.");

    public static NativeOperation<ActionFlowEndedRequest, Empty> ActionFlowEnded { get; } =
        Plugin<ActionFlowEndedRequest, Empty>("action_flow.ended", Instance, "Tells that an action ended without a result.");

    public static NativeOperation<NotificationRequest, Empty> NotificationSend { get; } =
        Plugin<NotificationRequest, Empty>("notification.send", Instance, "Sends a notification to people. Fails when a channel did not take it or none applied; the host then sends it again, for up to 24 hours.");

    public static NativeOperation<NotificationRequest, NotificationTestResponse> NotificationTest { get; } =
        Plugin<NotificationRequest, NotificationTestResponse>("notification.test", Instance, "Sends a test notification and says how each channel did; a channel that failed is no failure of the operation.");

    public static NativeOperation<ViewBuildRequest, ViewBuildResponse> ViewBuild { get; } =
        Plugin<ViewBuildRequest, ViewBuildResponse>("view.build", Instance, "Builds the content of a view in the panel.");

    public static NativeOperation<Empty, DiagnosticsCollectResponse> DiagnosticsCollect { get; } =
        Plugin<Empty, DiagnosticsCollectResponse>("diagnostics.collect", Instance, "Collects values for a diagnostics download.");

    public static NativeOperation<Empty, DiagnosticsViewResponse> DiagnosticsView { get; } =
        Plugin<Empty, DiagnosticsViewResponse>("diagnostics.view", Instance, "Builds the diagnostics view in the panel.");

    public static NativeOperation<Empty, DiscoveryScanResponse> DiscoveryScan { get; } =
        Plugin<Empty, DiscoveryScanResponse>("discovery.scan", Instance, "Looks for devices that could be added.");

    public static NativeOperation<Empty, OnboardingContext> OnboardingContext { get; } =
        Plugin<Empty, OnboardingContext>("onboarding.context", Instance, "Gives what an app needs to bring a new device into the network.");

    public static NativeOperation<OnboardingCompleteRequest, CommissionResult> OnboardingComplete { get; } =
        Plugin<OnboardingCompleteRequest, CommissionResult>("onboarding.complete", Instance, "Takes over a device that an app brought into the network.");

    public static NativeOperation<HttpEndpointRequest, HttpEndpointResponse> HttpRequest { get; } =
        Plugin<HttpEndpointRequest, HttpEndpointResponse>("http.request", Instance, "Answers an HTTP request to the plugin's endpoint.");

    public static NativeOperation<CameraSourceRequest, CameraMediaOriginResponse> CameraMediaOrigin { get; } =
        Plugin<CameraSourceRequest, CameraMediaOriginResponse>("camera.media_origin", Instance, "Says where the host reads a camera's pictures and streams.");

    public static NativeOperation<CameraSourceRequest, CameraPlaneIngestResponse> CameraPlaneIngest { get; } =
        Plugin<CameraSourceRequest, CameraPlaneIngestResponse>("camera.plane_ingest", Instance, "Says how the media plane takes a camera's stream in.");

    public static NativeOperation<CameraSourceRequest, CameraCanNegotiateResponse> CameraCanNegotiate { get; } =
        Plugin<CameraSourceRequest, CameraCanNegotiateResponse>("camera.can_negotiate", Instance, "Says whether a camera takes WebRTC sessions now; a plugin that does not answer it says yes.");

    public static NativeOperation<CameraSessionOpenRequest, CameraSessionOpenResponse> CameraSessionOpen { get; } =
        Plugin<CameraSessionOpenRequest, CameraSessionOpenResponse>("camera.session_open", Instance, "Opens a WebRTC session with a camera.");

    public static NativeOperation<CameraSignalRequest, Empty> CameraSessionSignal { get; } =
        Plugin<CameraSignalRequest, Empty>("camera.session_signal", Instance, "Hands a signal of the viewer to a session; a failure ends the session.");

    public static NativeOperation<CameraSessionCloseRequest, Empty> CameraSessionClose { get; } =
        Plugin<CameraSessionCloseRequest, Empty>("camera.session_close", Instance, "Closes a WebRTC session.");

    public static NativeOperation<PeerCallRequest, PeerResponse> PeerCall { get; } =
        Plugin<PeerCallRequest, PeerResponse>("peer.call", Instance, "Answers a call of another plugin.");

    public static NativeOperation<Empty, DrainCaptureResponse> DrainCapture { get; } =
        Plugin<Empty, DrainCaptureResponse>("drain.capture", Instance, "Gives the state that the next process of the instance takes over. Comes just before stop and has 5 seconds.");

    public static NativeOperation<DrainRestoreRequest, Empty> DrainRestore { get; } =
        Plugin<DrainRestoreRequest, Empty>("drain.restore", Instance, "Takes over the state of the previous process of the instance, after start has succeeded. An older version of the plugin may have written it.");

    public static NativeOperation<FeedEventRequest, Empty> FeedEvent { get; } =
        Plugin<FeedEventRequest, Empty>("feed.event", Instance, "Hands over a device state of a feed the instance subscribed to.");

    public static NativeOperation<Empty, OAuthRefreshContextResponse> OAuthRefreshContext { get; } =
        Plugin<Empty, OAuthRefreshContextResponse>("oauth.refresh_context", Instance, "Gives what the host needs to refresh the instance's OAuth tokens.");

    public static NativeOperation<ConnectionResourceRequest, Empty> ConnectionLost { get; } =
        Plugin<ConnectionResourceRequest, Empty>("connection.lost", Instance, "Tells that the instance no longer holds a connection, so that it closes it. Neither its own connection.release nor its stop causes this.");

    public static NativeOperation<Empty, HostInfo> HostInfo { get; } =
        Host<Empty, HostInfo>("host.info", Any, "Says who the caller is and what it may use.");

    public static NativeOperation<DeviceDiscoveredRequest, Empty> DeviceDiscovered { get; } =
        Host<DeviceDiscoveredRequest, Empty>("device.discovered", Instance | NativeScopes.Type, "Reports a device with everything it can do; of the type only a repair flow can.");

    public static NativeOperation<DeviceRemovedRequest, Empty> DeviceRemoved { get; } =
        Host<DeviceRemovedRequest, Empty>("device.removed", Instance | NativeScopes.Type, "Reports that a device is gone for good; of the type only a repair flow can.");

    public static NativeOperation<DeviceStateRequest, Empty> DeviceState { get; } =
        Host<DeviceStateRequest, Empty>("device.state", Instance | NativeScopes.Type, "Reports the state of a device; of the type only a repair flow can.");

    public static NativeOperation<DeviceCapabilitiesRequest, Empty> DeviceCapabilities { get; } =
        Host<DeviceCapabilitiesRequest, Empty>("device.capabilities", Instance | NativeScopes.Type, "Reports what a device can do now, when that changed; of the type only a repair flow can.");

    public static NativeOperation<DeviceAvailabilityRequest, Empty> DeviceAvailability { get; } =
        Host<DeviceAvailabilityRequest, Empty>("device.availability", Instance | NativeScopes.Type, "Reports whether a device is reachable; of the type only a repair flow can.");

    public static NativeOperation<DeviceEventRequest, Empty> DeviceEvent { get; } =
        Host<DeviceEventRequest, Empty>("device.event", Instance | NativeScopes.Type, "Reports a momentary event, such as a pressed button; of the type only a repair flow can.");

    public static NativeOperation<HealthReport, Empty> HealthReport { get; } =
        Host<HealthReport, Empty>("health.report", Instance, "Reports how the instance is doing, as soon as that changes. Fails with INVALID_OPERATION when the plugin answers health.get: it is asked then.");

    public static NativeOperation<Empty, DeviceListResponse> DevicesList { get; } =
        Host<Empty, DeviceListResponse>("devices.list", Any, "Lists the devices the plugin may see.");

    public static NativeOperation<DeviceIdRequest, DeviceGetResponse> DevicesGet { get; } =
        Host<DeviceIdRequest, DeviceGetResponse>("devices.get", Any, "Gives one device in detail.");

    public static NativeOperation<UserIdRequest, DeviceListResponse> DevicesListForUser { get; } =
        Host<UserIdRequest, DeviceListResponse>("devices.list_for_user", Any, "Lists the devices a user may see.");

    public static NativeOperation<DevicesGetForUserRequest, DeviceDetailsResponse> DevicesGetForUser { get; } =
        Host<DevicesGetForUserRequest, DeviceDetailsResponse>("devices.get_for_user", Any, "Gives several devices in detail, those the user may see.");

    public static NativeOperation<DeviceCommandRequest, DeviceCommandResult> DevicesCommand { get; } =
        Host<DeviceCommandRequest, DeviceCommandResult>("devices.command", Any, "Sends a command to a device.");

    public static NativeOperation<DeviceCommandForUserRequest, DeviceCommandResult> DevicesCommandForUser { get; } =
        Host<DeviceCommandForUserRequest, DeviceCommandResult>("devices.command_for_user", Any, "Sends a command to a device with the rights of a user.");

    public static NativeOperation<DeviceRawPropertiesRequest, DeviceCommandResult> DevicesRawProperties { get; } =
        Host<DeviceRawPropertiesRequest, DeviceCommandResult>("devices.raw_properties", Any, "Writes vendor properties of a device.");

    public static NativeOperation<DeviceContributeEventRequest, DeviceContributeEventResponse> DevicesContributeEvent { get; } =
        Host<DeviceContributeEventRequest, DeviceContributeEventResponse>("devices.contribute_event", Instance, "Adds an event to a device of another plugin.");

    public static NativeOperation<DeviceIdRequest, DeviceMetadataResponse> DevicesMetadataGet { get; } =
        Host<DeviceIdRequest, DeviceMetadataResponse>("devices.metadata.get", Any, "Reads the metadata of a device.");

    public static NativeOperation<DeviceMetadataSetRequest, Empty> DevicesMetadataSet { get; } =
        Host<DeviceMetadataSetRequest, Empty>("devices.metadata.set", Instance | NativeScopes.Type, "Replaces the metadata of a device of this instance; of the type only a repair flow can.");

    public static NativeOperation<DeviceIdRequest, Empty> DevicesMetadataDelete { get; } =
        Host<DeviceIdRequest, Empty>("devices.metadata.delete", Instance | NativeScopes.Type, "Clears the metadata of a device of this instance; of the type only a repair flow can.");

    public static NativeOperation<Empty, DeviceMetadataAllResponse> DevicesMetadataAll { get; } =
        Host<Empty, DeviceMetadataAllResponse>("devices.metadata.all", Any, "Reads the metadata of all devices the plugin may see.");

    public static NativeOperation<FeedRequest, Empty> DevicesFeedSubscribe { get; } =
        Host<FeedRequest, Empty>("devices.feed.subscribe", Instance, "Starts feed.event for the state changes the plugin may see, one at a time. A plugin that is slow gets only the newest state of a device.");

    public static NativeOperation<FeedRequest, Empty> DevicesFeedUnsubscribe { get; } =
        Host<FeedRequest, Empty>("devices.feed.unsubscribe", Instance, "Stops feed.event.");

    public static NativeOperation<InstanceIdRequest, SettingsConfigGetResponse> SettingsConfigGet { get; } =
        Host<InstanceIdRequest, SettingsConfigGetResponse>("settings.config.get", Any, "Reads the configuration of an instance.");

    public static NativeOperation<SettingsConfigSaveRequest, Empty> SettingsConfigSave { get; } =
        Host<SettingsConfigSaveRequest, Empty>("settings.config.save", Any, "Saves the configuration of an instance.");

    public static NativeOperation<InstanceIdRequest, Empty> SettingsConfigDelete { get; } =
        Host<InstanceIdRequest, Empty>("settings.config.delete", Any, "Deletes the configuration of an instance.");

    public static NativeOperation<SettingsValueGetRequest, SettingsValueGetResponse> SettingsValueGet { get; } =
        Host<SettingsValueGetRequest, SettingsValueGetResponse>("settings.value.get", Any, "Reads a setting. A saved null reads like a setting that does not exist.");

    public static NativeOperation<SettingsValueSaveRequest, Empty> SettingsValueSave { get; } =
        Host<SettingsValueSaveRequest, Empty>("settings.value.save", Any, "Saves a setting.");

    public static NativeOperation<KeyRequest, CacheValueResponse> CacheGet { get; } =
        Host<KeyRequest, CacheValueResponse>("cache.get", Any, "Reads a cached value.");

    public static NativeOperation<KeyRequest, CacheValueResponse> CacheGetDelete { get; } =
        Host<KeyRequest, CacheValueResponse>("cache.get_delete", Any, "Reads a cached value and removes it in one step.");

    public static NativeOperation<CacheSetRequest, Empty> CacheSet { get; } =
        Host<CacheSetRequest, Empty>("cache.set", Any, "Caches a value.");

    public static NativeOperation<CacheSetRequest, CacheTrySetResponse> CacheTrySet { get; } =
        Host<CacheSetRequest, CacheTrySetResponse>("cache.try_set", Any, "Caches a value unless the key has one.");

    public static NativeOperation<KeyRequest, Empty> CacheRemove { get; } =
        Host<KeyRequest, Empty>("cache.remove", Any, "Removes a cached value.");

    public static NativeOperation<KeyRequest, StorageExistsResponse> StorageExists { get; } =
        Host<KeyRequest, StorageExistsResponse>("storage.exists", Any, "Says whether an object exists.");

    public static NativeOperation<KeyRequest, StorageMetadataResponse> StorageMetadata { get; } =
        Host<KeyRequest, StorageMetadataResponse>("storage.metadata", Any, "Gives size and times of an object.");

    public static NativeOperation<KeyRequest, StorageDeleteResponse> StorageDelete { get; } =
        Host<KeyRequest, StorageDeleteResponse>("storage.delete", Any, "Deletes an object.");

    public static NativeOperation<Empty, StorageLimitsResponse> StorageLimits { get; } =
        Host<Empty, StorageLimitsResponse>("storage.limits", Any, "Gives the limits of the storage.");

    public static NativeOperation<StoragePutRequest, Empty> StoragePut { get; } =
        Host<StoragePutRequest, Empty>("storage.put", Any, "Stores a small object in one call.");

    public static NativeOperation<KeyRequest, StorageReadOpenResponse> StorageReadOpen { get; } =
        Host<KeyRequest, StorageReadOpenResponse>("storage.read.open", Any, "Starts reading an object and gives its first chunk.");

    public static NativeOperation<StorageHandleRequest, StorageChunkResponse> StorageReadNext { get; } =
        Host<StorageHandleRequest, StorageChunkResponse>("storage.read.next", Any, "Gives the next chunk of an object.");

    public static NativeOperation<StorageWriteOpenRequest, StorageWriteOpenResponse> StorageWriteOpen { get; } =
        Host<StorageWriteOpenRequest, StorageWriteOpenResponse>("storage.write.open", Any, "Starts writing an object in chunks.");

    public static NativeOperation<StorageWriteChunkRequest, Empty> StorageWriteChunk { get; } =
        Host<StorageWriteChunkRequest, Empty>("storage.write.chunk", Any, "Writes the next chunk of an object.");

    public static NativeOperation<StorageHandleRequest, Empty> StorageWriteCommit { get; } =
        Host<StorageHandleRequest, Empty>("storage.write.commit", Any, "Ends writing; only now the object exists.");

    public static NativeOperation<StorageListOpenRequest, StorageListResponse> StorageListOpen { get; } =
        Host<StorageListOpenRequest, StorageListResponse>("storage.list.open", Any, "Starts listing keys and gives the first page.");

    public static NativeOperation<StorageHandleRequest, StorageListResponse> StorageListNext { get; } =
        Host<StorageHandleRequest, StorageListResponse>("storage.list.next", Any, "Gives the next page of keys.");

    public static NativeOperation<StorageHandleRequest, Empty> StorageClose { get; } =
        Host<StorageHandleRequest, Empty>("storage.close", Any, "Gives up reading, writing or listing before its end.");

    public static NativeOperation<DataRequest, DataResponse> DataProtect { get; } =
        Host<DataRequest, DataResponse>("data.protect", Any, "Encrypts bytes with a key of the instance; blocks and other operations of the type share one of their own.");

    public static NativeOperation<DataRequest, DataResponse> DataUnprotect { get; } =
        Host<DataRequest, DataResponse>("data.unprotect", Any, "Decrypts bytes that data.protect encrypted for the same instance.");

    public static NativeOperation<Empty, SceneListResponse> ScenesList { get; } =
        Host<Empty, SceneListResponse>("scenes.list", Any, "Lists the scenes.");

    public static NativeOperation<SceneIdRequest, Empty> ScenesActivate { get; } =
        Host<SceneIdRequest, Empty>("scenes.activate", Any, "Activates a scene.");

    public static NativeOperation<UserIdRequest, PushListResponse> PushList { get; } =
        Host<UserIdRequest, PushListResponse>("push.list", Any, "Lists the push devices of a user.");

    public static NativeOperation<PushDeleteRequest, Empty> PushDelete { get; } =
        Host<PushDeleteRequest, Empty>("push.delete", Any, "Deletes a push device whose token is dead.");

    public static NativeOperation<InstanceIdRequest, OAuthTokensResponse> OAuthTokens { get; } =
        Host<InstanceIdRequest, OAuthTokensResponse>("oauth.tokens", Any, "Gives the current OAuth tokens of an instance.");

    public static NativeOperation<Empty, PeersListResponse> PeersList { get; } =
        Host<Empty, PeersListResponse>("peers.list", Any, "Lists the plugin instances that take calls.");

    public static NativeOperation<PeerInvokeRequest, PeerResponse> PeersInvoke { get; } =
        Host<PeerInvokeRequest, PeerResponse>("peers.invoke", Any, "Calls another plugin.");

    public static NativeOperation<Empty, NotifyOutputsResponse> NotifyOutputs { get; } =
        Host<Empty, NotifyOutputsResponse>("notify.outputs", Any, "Lists the running output instances of this plugin.");

    public static NativeOperation<NotifySendRequest, Empty> NotifySend { get; } =
        Host<NotifySendRequest, Empty>("notify.send", Any, "Sends a notification through an output instance of this plugin.");

    public static NativeOperation<NotifySendRequest, NotificationTestResponse> NotifyTest { get; } =
        Host<NotifySendRequest, NotificationTestResponse>("notify.test", Any, "Sends a test notification through an output instance of this plugin and says how each channel did.");

    public static NativeOperation<IssueReport, Empty> IssueRaise { get; } =
        Host<IssueReport, Empty>("issue.raise", Instance | NativeScopes.Type, "Shows a problem to the people of the home; of the type only a repair flow can.");

    public static NativeOperation<IssueClearRequest, Empty> IssueClear { get; } =
        Host<IssueClearRequest, Empty>("issue.clear", Instance | NativeScopes.Type, "Takes a problem back once it is solved; of the type only a repair flow can.");

    public static NativeOperation<AuditWriteRequest, Empty> AuditWrite { get; } =
        Host<AuditWriteRequest, Empty>("audit.write", Any, "Writes an entry into the audit log.");

    public static NativeOperation<ConnectionResourceRequest, ConnectionHeldResponse> ConnectionAcquire { get; } =
        Host<ConnectionResourceRequest, ConnectionHeldResponse>("connection.acquire", Instance, "Tries to become the only replica that holds a connection. Answer connection.lost, or look with connection.is_owned: another replica can take it over.");

    public static NativeOperation<ConnectionResourceRequest, ConnectionHeldResponse> ConnectionIsOwned { get; } =
        Host<ConnectionResourceRequest, ConnectionHeldResponse>("connection.is_owned", Instance, "Says whether this replica still holds a connection.");

    public static NativeOperation<ConnectionResourceRequest, Empty> ConnectionRelease { get; } =
        Host<ConnectionResourceRequest, Empty>("connection.release", Instance, "Gives a connection up.");

    public static NativeOperation<ConnectionCommandRequest, Empty> ConnectionCommand { get; } =
        Host<ConnectionCommandRequest, Empty>("connection.command", Instance, "Sends a device command to the replica that holds the connection.");

    public static NativeOperation<ConnectionResourceRequest, Empty> ConnectionResync { get; } =
        Host<ConnectionResourceRequest, Empty>("connection.resync", Instance, "Asks the replica that holds the connection to resync.");

    public static NativeOperation<CameraSignalRequest, Empty> CameraSignal { get; } =
        Host<CameraSignalRequest, Empty>("camera.signal", Instance, "Hands a signal of the camera to the viewer.");

    public static NativeOperation<MetricsReportRequest, Empty> MetricsReport { get; } =
        Host<MetricsReportRequest, Empty>("metrics.report", Any, "Reports measurements for the host's metrics.");

    public static NativeOperation<Empty, EgressProxyResponse> EgressProxy { get; } =
        Host<Empty, EgressProxyResponse>("egress.proxy", Any, "Gives the proxy that requests to the outside go through.");

    public static NativeOperation<Empty, TlsTrustResponse> TlsTrust { get; } =
        Host<Empty, TlsTrustResponse>("tls.trust", Any, "Gives the certificate authorities the home trusts besides the public ones.");

    public static NativeOperation<TlsAcceptedRequest, Empty> TlsAccepted { get; } =
        Host<TlsAcceptedRequest, Empty>("tls.accepted", Any, "Reports that a server's certificate was accepted.");

    public static NativeOperation<TlsRejectedRequest, Empty> TlsRejected { get; } =
        Host<TlsRejectedRequest, Empty>("tls.rejected", Any, "Reports a server certificate that was refused, so that the operator can trust it.");

    public static NativeOperation<DeviceCommandRequest, DeviceCommandResult> ScriptDevicesControl { get; } =
        Host<DeviceCommandRequest, DeviceCommandResult>("script.devices.control", Run, "Sends a command to a device as the workflow's owner.");

    public static NativeOperation<DeviceRawPropertiesRequest, DeviceCommandResult> ScriptDevicesRawProperties { get; } =
        Host<DeviceRawPropertiesRequest, DeviceCommandResult>("script.devices.raw_properties", Run, "Writes vendor properties of a device as the workflow's owner.");

    public static NativeOperation<DeviceIdRequest, DeviceDetail> ScriptDevicesGet { get; } =
        Host<DeviceIdRequest, DeviceDetail>("script.devices.get", Run, "Gives one device in detail.");

    public static NativeOperation<Empty, DeviceListResponse> ScriptDevicesList { get; } =
        Host<Empty, DeviceListResponse>("script.devices.list", Run, "Lists the devices the workflow's owner may see.");

    public static NativeOperation<DeviceIdsRequest, DeviceDetailsResponse> ScriptDevicesMany { get; } =
        Host<DeviceIdsRequest, DeviceDetailsResponse>("script.devices.many", Run, "Gives several devices in detail.");

    public static NativeOperation<DeviceHistoryRequest, DeviceHistory> ScriptDevicesHistory { get; } =
        Host<DeviceHistoryRequest, DeviceHistory>("script.devices.history", Run, "Gives the recent measurements and state changes of a device.");

    public static NativeOperation<SceneIdRequest, SceneActivation> ScriptScenesActivate { get; } =
        Host<SceneIdRequest, SceneActivation>("script.scenes.activate", Run, "Activates a scene.");

    public static NativeOperation<Empty, SceneListResponse> ScriptScenesList { get; } =
        Host<Empty, SceneListResponse>("script.scenes.list", Run, "Lists the scenes the workflow's owner may see.");

    public static NativeOperation<SceneIdRequest, SceneDetail> ScriptScenesGet { get; } =
        Host<SceneIdRequest, SceneDetail>("script.scenes.get", Run, "Gives one scene in detail.");

    public static NativeOperation<Empty, WorkflowListResponse> ScriptWorkflowsList { get; } =
        Host<Empty, WorkflowListResponse>("script.workflows.list", Run, "Lists the workflows of the owner.");

    public static NativeOperation<WorkflowIdRequest, WorkflowResponse> ScriptWorkflowsGet { get; } =
        Host<WorkflowIdRequest, WorkflowResponse>("script.workflows.get", Run, "Gives one workflow in detail.");

    public static NativeOperation<WorkflowTriggerRequest, WorkflowTriggerResponse> ScriptWorkflowsTrigger { get; } =
        Host<WorkflowTriggerRequest, WorkflowTriggerResponse>("script.workflows.trigger", Run, "Runs another workflow and gives its outputs.");

    public static NativeOperation<HelperIdRequest, HelperGetResponse> ScriptHelpersGet { get; } =
        Host<HelperIdRequest, HelperGetResponse>("script.helpers.get", Run, "Reads a helper.");

    public static NativeOperation<HelperListRequest, HelperListResponse> ScriptHelpersList { get; } =
        Host<HelperListRequest, HelperListResponse>("script.helpers.list", Run, "Lists the helpers.");

    public static NativeOperation<HelperSetRequest, Empty> ScriptHelpersSet { get; } =
        Host<HelperSetRequest, Empty>("script.helpers.set", Run, "Sets a helper.");

    public static NativeOperation<HelperIncrementRequest, Empty> ScriptHelpersIncrement { get; } =
        Host<HelperIncrementRequest, Empty>("script.helpers.increment", Run, "Adds to a counter in one step.");

    public static NativeOperation<Empty, RoomListResponse> ScriptRooms { get; } =
        Host<Empty, RoomListResponse>("script.rooms", Run, "Lists the rooms.");

    public static NativeOperation<Empty, Home> ScriptHome { get; } =
        Host<Empty, Home>("script.home", Run, "Gives the home and its settings.");

    public static NativeOperation<NotificationRequest, Empty> ScriptNotify { get; } =
        Host<NotificationRequest, Empty>("script.notify", Run, "Sends a notification, to the workflow's owner unless a user is named.");

    public static NativeOperation<Empty, ClockResponse> ScriptClock { get; } =
        Host<Empty, ClockResponse>("script.clock", Run, "Gives the host's time.");

    public static NativeOperation<HttpCheckRequest, HttpCheckResponse> ScriptHttpCheck { get; } =
        Host<HttpCheckRequest, HttpCheckResponse>("script.http_check", Run, "Says whether a block may call an address.");

    public static NativeOperation<BlockSecretRequest, BlockSecretResponse> BlockSecret { get; } =
        Host<BlockSecretRequest, BlockSecretResponse>("block.secret", Run, "Gives the plain values of a secret input.");

    /// <summary>Every operation, in the order of the documentation.</summary>
    public static IReadOnlyList<NativeOperation> All { get; } = List.AsReadOnly();

    /// <summary>Finds an operation by its name.</summary>
    /// <param name="name">The name, for example <c>device.state</c>.</param>
    /// <returns>The operation, or <see langword="null"/> when this version of the SDK has none of that name.</returns>
    public static NativeOperation? Find(string name) => ByName.Value.GetValueOrDefault(name);

    private static NativeOperation<TRequest, TResponse> Plugin<TRequest, TResponse>(string name, NativeScopes scopes, string summary, string since = "1.14.0")
        where TRequest : class
        where TResponse : class =>
        Add(new NativeOperation<TRequest, TResponse>(name, NativeOperationDirection.Plugin, scopes, since, summary));

    private static NativeOperation<TRequest, TResponse> Host<TRequest, TResponse>(string name, NativeScopes scopes, string summary, string since = "1.14.0")
        where TRequest : class
        where TResponse : class =>
        Add(new NativeOperation<TRequest, TResponse>(name, NativeOperationDirection.Host, scopes, since, summary));

    private static NativeOperation<TRequest, TResponse> Add<TRequest, TResponse>(NativeOperation<TRequest, TResponse> operation)
        where TRequest : class
        where TResponse : class
    {
        List.Add(operation);
        return operation;
    }
}
