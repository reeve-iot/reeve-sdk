using System.Text.Json.Serialization.Metadata;

namespace Reeve.PluginNative;

/// <summary>Who answers an operation.</summary>
public enum NativeOperationDirection
{
    /// <summary>The host asks, the plugin answers in its <c>call</c>.</summary>
    Plugin,

    /// <summary>The plugin asks with <c>reeve_call</c>, the host answers.</summary>
    Host,
}

/// <summary>The kinds of <c>reeve_host</c> an operation goes with.</summary>
[Flags]
public enum NativeScopes
{
    /// <summary>A running instance of the plugin: the <c>reeve_host</c> of <c>create</c>, and the one of each call to the instance.</summary>
    Instance = 1,

    /// <summary>The plugin type without an instance: a config flow, a repair flow, an alert subscriber.</summary>
    Type = 2,

    /// <summary>One run of a block.</summary>
    Run = 4,

    /// <summary>Every <c>reeve_host</c>.</summary>
    Any = Instance | Type | Run,
}

/// <summary>One operation of the native plugin contract.</summary>
public abstract class NativeOperation
{
    private protected NativeOperation(
        string name, NativeOperationDirection direction, NativeScopes scopes, string since, string summary)
    {
        Name = name;
        Direction = direction;
        Scopes = scopes;
        Since = since;
        Summary = summary;
    }

    /// <summary>The name that <c>call</c> and <c>reeve_call</c> carry, for example <c>device.state</c>.</summary>
    public string Name { get; }

    /// <summary>Who answers.</summary>
    public NativeOperationDirection Direction { get; }

    /// <summary>The kinds of <c>reeve_host</c> it goes with.</summary>
    public NativeScopes Scopes { get; }

    /// <summary>The SDK version that introduced it.</summary>
    public string Since { get; }

    /// <summary>One sentence that says what it does.</summary>
    public string Summary { get; }

    /// <summary>The JSON contract of the request.</summary>
    public abstract JsonTypeInfo RequestInfo { get; }

    /// <summary>The JSON contract of the answer.</summary>
    public abstract JsonTypeInfo ResponseInfo { get; }

    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>An operation with the types of its request and its answer.</summary>
/// <typeparam name="TRequest">The record of the request.</typeparam>
/// <typeparam name="TResponse">The record of the answer.</typeparam>
public sealed class NativeOperation<TRequest, TResponse> : NativeOperation
    where TRequest : class
    where TResponse : class
{
    internal NativeOperation(
        string name, NativeOperationDirection direction, NativeScopes scopes, string since, string summary)
        : base(name, direction, scopes, since, summary)
    {
    }

    /// <inheritdoc />
    public override JsonTypeInfo<TRequest> RequestInfo => NativeJson.Info<TRequest>();

    /// <inheritdoc />
    public override JsonTypeInfo<TResponse> ResponseInfo => NativeJson.Info<TResponse>();
}
