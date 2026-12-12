using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Reeve.Adapters.Protocol;
using Reeve.Adapters.Protocol.Session;
using Reeve.Adapters.Protocol.Session.Client;

namespace Reeve.Native;

internal static unsafe class NativeExports
{
    private static readonly nint SdkVersion = (nint)Utf8Text.Allocate(
        typeof(NativeExports).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0");

    [UnmanagedCallersOnly(EntryPoint = "reeve_abi_version", CallConvs = [typeof(CallConvCdecl)])]
    public static uint AbiVersion() => NativeAbi.Version;

    [UnmanagedCallersOnly(EntryPoint = "reeve_sdk_version", CallConvs = [typeof(CallConvCdecl)])]
    public static byte* SdkVersionText() => (byte*)SdkVersion;

    [UnmanagedCallersOnly(EntryPoint = "reeve_last_error", CallConvs = [typeof(CallConvCdecl)])]
    public static byte* LastErrorText() => LastError.Current;

    [UnmanagedCallersOnly(EntryPoint = "reeve_session_create", CallConvs = [typeof(CallConvCdecl)])]
    public static int SessionCreate(NativeSessionConfig* config, NativeSessionCallbacks* callbacks, nint* session) =>
        Guard(() => CreateSession(config, callbacks, session));

    [UnmanagedCallersOnly(EntryPoint = "reeve_session_create_from_environment", CallConvs = [typeof(CallConvCdecl)])]
    public static int SessionCreateFromEnvironment(NativeSessionCallbacks* callbacks, nint* session) =>
        Guard(() => CreateSessionFromEnvironment(callbacks, session));

    [UnmanagedCallersOnly(EntryPoint = "reeve_session_start", CallConvs = [typeof(CallConvCdecl)])]
    public static int SessionStart(nint session) => Guard(() => WithSession(session, s => s.Start()));

    [UnmanagedCallersOnly(EntryPoint = "reeve_session_publish_state", CallConvs = [typeof(CallConvCdecl)])]
    public static int SessionPublishState(nint session, byte* json) =>
        Guard(() => WithSession(session, s => Publish(json, AdapterProtocolJsonContext.Default.DeviceStateMessage, ValidateState, state => s.Client.PublishAsync(state))));

    [UnmanagedCallersOnly(EntryPoint = "reeve_session_publish_discovered", CallConvs = [typeof(CallConvCdecl)])]
    public static int SessionPublishDiscovered(nint session, byte* json) =>
        Guard(() => WithSession(session, s => Publish(json, AdapterProtocolJsonContext.Default.DiscoveredDeviceMessage, ValidateDiscovered, discovered => s.Client.PublishAsync(discovered))));

    [UnmanagedCallersOnly(EntryPoint = "reeve_session_publish_health", CallConvs = [typeof(CallConvCdecl)])]
    public static int SessionPublishHealth(nint session, byte* json) =>
        Guard(() => WithSession(session, s => Publish(json, AdapterProtocolJsonContext.Default.AdapterHealthMessage, ValidateHealth, health => s.Client.PublishAsync(health))));

    [UnmanagedCallersOnly(EntryPoint = "reeve_session_publish_data", CallConvs = [typeof(CallConvCdecl)])]
    public static int SessionPublishData(nint session, byte* dataKind, byte* json) =>
        Guard(() => WithSession(session, s => PublishData(s, dataKind, json)));

    [UnmanagedCallersOnly(EntryPoint = "reeve_session_stop", CallConvs = [typeof(CallConvCdecl)])]
    public static int SessionStop(nint session) => Guard(() => WithSession(session, s =>
    {
        if (CallbackScope.IsActive)
        {
            return LastError.Set(NativeStatus.ReentrantCall, "reeve_session_stop waits for every callback to return, so it cannot be called from inside one.");
        }

        s.Stop();
        return NativeStatus.Ok;
    }));

    [UnmanagedCallersOnly(EntryPoint = "reeve_session_free", CallConvs = [typeof(CallConvCdecl)])]
    public static int SessionFree(nint session) => Guard(() =>
    {
        if (CallbackScope.IsActive)
        {
            return LastError.Set(NativeStatus.ReentrantCall, "reeve_session_free waits for every callback to return, so it cannot be called from inside one.");
        }

        if (!NativeHandles.Sessions.TryRemove(session, out var removed))
        {
            return LastError.Set(NativeStatus.InvalidHandle, "The session handle is not live: it was never created or was already freed.");
        }

        removed.Stop();
        return NativeStatus.Ok;
    });

    [UnmanagedCallersOnly(EntryPoint = "reeve_reply_snapshot", CallConvs = [typeof(CallConvCdecl)])]
    public static int ReplySnapshot(nint reply, byte* json) => Guard(() =>
    {
        if (!NativeHandles.Replies.TryGet(reply, out var target))
        {
            return LastError.Set(NativeStatus.InvalidHandle, "The reply handle is valid only during the build_snapshot callback that received it.");
        }

        var status = Parse(json, AdapterProtocolJsonContext.Default.SnapshotPayload, out var snapshot);
        if (status != NativeStatus.Ok)
        {
            return status;
        }

        if (snapshot!.Devices is null || snapshot.States is null)
        {
            return LastError.Set(NativeStatus.InvalidArgument, "A snapshot carries both a 'devices' and a 'states' array; send [] for an empty one.");
        }

        target.Snapshot = snapshot;
        return NativeStatus.Ok;
    });

    [UnmanagedCallersOnly(EntryPoint = "reeve_command_respond", CallConvs = [typeof(CallConvCdecl)])]
    public static int CommandRespond(nint command, byte* json) => Guard(() =>
    {
        if (!NativeHandles.Commands.TryGet(command, out var pending))
        {
            return LastError.Set(NativeStatus.InvalidHandle, "The command handle is not live: it was already answered or never issued.");
        }

        var status = Parse(json, AdapterProtocolJsonContext.Default.AdapterCommandResponse, out var response);
        if (status != NativeStatus.Ok)
        {
            return status;
        }

        NativeHandles.Commands.TryRemove(command, out _);
        pending.Complete(response!);
        return NativeStatus.Ok;
    });

    private static int CreateSession(NativeSessionConfig* config, NativeSessionCallbacks* callbacks, nint* session)
    {
        if (config == null || session == null)
        {
            return LastError.Set(NativeStatus.InvalidArgument, "config and session must not be NULL.");
        }

        if (config->StructSize < (uint)sizeof(NativeSessionConfig))
        {
            return LastError.Set(NativeStatus.InvalidArgument, $"config->struct_size is {config->StructSize}; set it to sizeof(reeve_session_config).");
        }

        var callbackStatus = ReadCallbacks(callbacks, out var copied);
        if (callbackStatus != NativeStatus.Ok)
        {
            return callbackStatus;
        }

        if (!Utf8Text.TryRead(config->GatewayUrl, out var url) || !Uri.TryCreate(url, UriKind.Absolute, out var gatewayUrl)
            || (gatewayUrl.Scheme != "ws" && gatewayUrl.Scheme != "wss"))
        {
            return LastError.Set(NativeStatus.InvalidArgument, "gateway_url must be an absolute ws:// or wss:// URL in UTF-8.");
        }

        if (!RequireText(config->WorkloadToken, "workload_token", out var token)
            || !RequireText(config->InstanceId, "instance_id", out var instanceId)
            || !RequireText(config->AppVersion, "app_version", out var appVersion)
            || !RequireText(config->SpecHash, "spec_hash", out var specHash))
        {
            return NativeStatus.InvalidArgument;
        }

        string? apiSchema = null;
        if (config->ApiSchema != null)
        {
            if (!Utf8Text.TryRead(config->ApiSchema, out var schema))
            {
                return LastError.Set(NativeStatus.InvalidArgument, "api_schema must be NULL or UTF-8 text.");
            }

            apiSchema = schema;
        }

        var options = new WorkloadSessionOptions
        {
            GatewayUrl = gatewayUrl,
            WorkloadToken = token,
            InstanceId = instanceId,
            AppVersion = appVersion,
            SpecHash = specHash,
            ApiSchema = apiSchema
        };

        *session = NativeHandles.Sessions.Add(new NativeSession(options, copied));
        return NativeStatus.Ok;
    }

    private static int CreateSessionFromEnvironment(NativeSessionCallbacks* callbacks, nint* session)
    {
        if (session == null)
        {
            return LastError.Set(NativeStatus.InvalidArgument, "session must not be NULL.");
        }

        var callbackStatus = ReadCallbacks(callbacks, out var copied);
        if (callbackStatus != NativeStatus.Ok)
        {
            return callbackStatus;
        }

        WorkloadSessionOptions options;
        try
        {
            options = WorkloadSessionEnvironment.FromEnvironment();
        }
        catch (InvalidOperationException ex)
        {
            return LastError.Set(NativeStatus.InvalidArgument, ex.Message);
        }

        *session = NativeHandles.Sessions.Add(new NativeSession(options, copied));
        return NativeStatus.Ok;
    }

    private static int ReadCallbacks(NativeSessionCallbacks* callbacks, out NativeSessionCallbacks copied)
    {
        copied = default;
        if (callbacks == null)
        {
            return LastError.Set(NativeStatus.InvalidArgument, "callbacks must not be NULL.");
        }

        if (callbacks->StructSize < (uint)sizeof(NativeSessionCallbacks))
        {
            return LastError.Set(NativeStatus.InvalidArgument, $"callbacks->struct_size is {callbacks->StructSize}; set it to sizeof(reeve_session_callbacks).");
        }

        if (callbacks->BuildSnapshot == null || callbacks->HandleCommand == null)
        {
            return LastError.Set(NativeStatus.InvalidArgument, "callbacks->build_snapshot and callbacks->handle_command are required.");
        }

        copied = *callbacks;
        return NativeStatus.Ok;
    }

    private static bool RequireText(byte* text, string name, out string value)
    {
        if (Utf8Text.TryRead(text, out value) && !string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        LastError.Set(NativeStatus.InvalidArgument, $"{name} must be non-blank UTF-8 text.");
        return false;
    }

    private static int PublishData(NativeSession session, byte* dataKind, byte* json)
    {
        if (!Utf8Text.TryRead(dataKind, out var kind))
        {
            return LastError.Set(NativeStatus.InvalidArgument, "data_kind must be UTF-8 text.");
        }

        var status = Parse(json, AdapterProtocolJsonContext.Default.JsonElement, out var payload);
        if (status != NativeStatus.Ok)
        {
            return status;
        }

        try
        {
            return session.Client.PublishAsync(payload, kind, AdapterProtocolJsonContext.Default.JsonElement)
                ? NativeStatus.Ok
                : NativeStatus.FrameDropped;
        }
        catch (ArgumentException ex)
        {
            return LastError.Set(NativeStatus.InvalidArgument, ex.Message);
        }
    }

    private static int Publish<T>(byte* json, JsonTypeInfo<T> typeInfo, Func<T, string?> validate, Func<T, bool> publish)
    {
        var status = Parse(json, typeInfo, out var message);
        if (status != NativeStatus.Ok)
        {
            return status;
        }

        if (validate(message!) is { } problem)
        {
            return LastError.Set(NativeStatus.InvalidArgument, problem);
        }

        return publish(message!) ? NativeStatus.Ok : NativeStatus.FrameDropped;
    }

    private static string? ValidateState(DeviceStateMessage state) =>
        string.IsNullOrWhiteSpace(state.ExternalId) || state.Telemetry is null
            ? "A state message needs a non-blank 'externalId' and a 'telemetry' object."
            : null;

    private static string? ValidateDiscovered(DiscoveredDeviceMessage discovered) =>
        string.IsNullOrWhiteSpace(discovered.ExternalId) || string.IsNullOrWhiteSpace(discovered.Vendor)
            ? "A discovered message needs a non-blank 'externalId' and 'vendor'."
            : null;

    private static string? ValidateHealth(AdapterHealthMessage health) =>
        string.IsNullOrWhiteSpace(health.AdapterType) || string.IsNullOrWhiteSpace(health.InstanceId)
        || string.IsNullOrWhiteSpace(health.Version) || health.Capabilities is null
            ? "A health message needs a non-blank 'adapterType', 'instanceId' and 'version', a 'status' and a 'capabilities' array."
            : null;

    private static int Parse<T>(byte* json, JsonTypeInfo<T> typeInfo, out T? value)
    {
        value = default;
        if (json == null)
        {
            return LastError.Set(NativeStatus.InvalidArgument, "The JSON argument must not be NULL.");
        }

        try
        {
            value = JsonSerializer.Deserialize(Utf8Text.Span(json), typeInfo);
        }
        catch (JsonException ex)
        {
            return LastError.Set(NativeStatus.InvalidJson, ex.Message);
        }

        return value is null
            ? LastError.Set(NativeStatus.InvalidJson, "The JSON argument is null; an object is required.")
            : NativeStatus.Ok;
    }

    private static int WithSession(nint session, Func<NativeSession, int> action) =>
        NativeHandles.Sessions.TryGet(session, out var target)
            ? action(target)
            : LastError.Set(NativeStatus.InvalidHandle, "The session handle is not live: it was never created or was already freed.");

    private static int Guard(Func<int> action)
    {
        LastError.Clear();
        try
        {
            return action();
        }
        catch (Exception ex)
        {
            return LastError.Set(NativeStatus.Internal, $"{ex.GetType().Name}: {ex.Message}");
        }
    }
}
