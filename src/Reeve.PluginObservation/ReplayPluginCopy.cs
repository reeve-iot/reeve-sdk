using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.Extensions.Logging;
using Reeve.PluginAbstractions;
using Reeve.PluginPackaging.Loading;

namespace Reeve.PluginObservation;

internal sealed class ReplayPluginCopy : IAsyncDisposable
{
    internal const string UnreferencedCodeMessage =
        "Loads the plugin assembly from a path and finds and instantiates its factory by reflection; the trimmer cannot see the plugin's types.";
    internal const string DynamicCodeMessage =
        "Loads and JIT-compiles the plugin assembly at runtime, which NativeAOT does not support.";

    private readonly PluginLoadContext _context;

    private ReplayPluginCopy(PluginLoadContext context, ObserveHostServices host, IReevePlugin plugin,
        string pluginTypeId)
    {
        _context = context;
        Host = host;
        Plugin = plugin;
        PluginTypeId = pluginTypeId;
        DataFrameIngestor = plugin as IAdapterDataFrameIngestor;
        TelemetryIngestor = plugin as IAdapterTelemetryIngestor;
        if (DataFrameIngestor is null && TelemetryIngestor is null)
            throw ObservationReplayException.Unusable(
                $"{pluginTypeId} implements neither {nameof(IAdapterDataFrameIngestor)} nor {nameof(IAdapterTelemetryIngestor)}, so there is no ingestor to replay frames through.");
        Consumer = plugin as IAdapterObservationConsumer
            ?? throw ObservationReplayException.Unusable(
                $"{pluginTypeId} does not implement {nameof(IAdapterObservationConsumer)}, so no replica of it observes anything.");
        Checkpoints = plugin as IAdapterObservationCheckpointSource;
    }

    public ObserveHostServices Host { get; }
    public IReevePlugin Plugin { get; }
    public string PluginTypeId { get; }
    public IAdapterDataFrameIngestor? DataFrameIngestor { get; }
    public IAdapterTelemetryIngestor? TelemetryIngestor { get; }
    public IAdapterObservationConsumer Consumer { get; }
    public IAdapterObservationCheckpointSource? Checkpoints { get; }

    [RequiresUnreferencedCode(UnreferencedCodeMessage)]
    [RequiresDynamicCode(DynamicCodeMessage)]
    public static ReplayPluginCopy Load(string dllPath, string replicaId, Guid instanceId, ILogger logger, bool follower)
    {
        var context = new PluginLoadContext(dllPath, $"observe-{replicaId}");
        var assembly = context.LoadFromAssemblyPath(dllPath);
        var factoryType = Array.Find(Types(assembly), t =>
            t is { IsClass: true, IsAbstract: false } && typeof(IPluginFactory).IsAssignableFrom(t))
            ?? throw ObservationReplayException.Unusable($"{Path.GetFileName(dllPath)} contains no {nameof(IPluginFactory)}.");
        var factory = (IPluginFactory)(Activator.CreateInstance(factoryType)
            ?? throw ObservationReplayException.Unusable($"{factoryType.FullName} could not be constructed."));
        var host = new ObserveHostServices(replicaId, owns: !follower, logger, new ObserveEffects(refuse: follower));
        var plugin = factory.Create(instanceId, new Dictionary<string, string>(StringComparer.Ordinal), host);
        return new ReplayPluginCopy(context, host, plugin, factory.PluginTypeId);
    }

    public async ValueTask DisposeAsync()
    {
        await Plugin.DisposeAsync().ConfigureAwait(false);
        Host.Dispose();
        _context.Retire();
    }

    [RequiresUnreferencedCode(UnreferencedCodeMessage)]
    private static Type[] Types(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return [.. ex.Types.OfType<Type>()];
        }
    }
}
