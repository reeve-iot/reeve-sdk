using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Reeve.Contracts.Devices;
using ReeveWorkflow.Abstractions;

namespace Reeve.PluginAbstractions;

/// <summary>The environment a workflow C# script compiles in: the assemblies it may use, the namespaces it imports and the
/// globals of <see cref="CSharpScriptContext"/> it sees. The plugin that runs scripts compiles against it and the host
/// describes it to the script editor from it, so both read one list.</summary>
public static class CSharpScriptEnvironment
{
    /// <summary>The assemblies a script may use. A script names no other assembly: <c>#r</c> is refused.</summary>
    public static IReadOnlyList<Assembly> ReferencedAssemblies { get; } =
    [
        typeof(CSharpScriptContext).Assembly,
        typeof(JsonSerializer).Assembly,
        typeof(Microsoft.CSharp.RuntimeBinder.Binder).Assembly,
        typeof(DeviceSummary).Assembly,
        typeof(ILogger).Assembly,
        typeof(HttpClient).Assembly,
        typeof(WorkflowResponse).Assembly,
    ];

    /// <summary>The namespaces a script imports without a <c>using</c> directive.</summary>
    public static IReadOnlyList<string> Imports { get; } =
    [
        "System",
        "System.Collections.Generic",
        "System.Linq",
        "System.Threading",
        "System.Threading.Tasks",
        "System.Text.Json",
        "Microsoft.Extensions.Logging",
        "Reeve.PluginAbstractions",
        "Reeve.Contracts",
        "Reeve.Contracts.Devices.Canonical",
        "Reeve.Contracts.Devices",
        "Reeve.Contracts.Scenes",
        "Reeve.Contracts.Household",
        "Reeve.Contracts.Automations",
        "ReeveWorkflow.Abstractions",
    ];

    /// <summary>The globals a script sees, one for each member of <see cref="CSharpScriptContext"/>, as the editor describes them.</summary>
    public static IReadOnlyList<CSharpScriptGlobal> Globals { get; } =
    [
        new(
            Name: nameof(CSharpScriptContext.Input),
            TypeName: "IReadOnlyDictionary<string, object?>",
            Description: "The block's input values, keyed by input-port name. Read-only.",
            Example: "var name = (string)Input[\"name\"];"),
        new(
            Name: nameof(CSharpScriptContext.Output),
            TypeName: "IDictionary<string, object?>",
            Description: "The block's output values, keyed by output-port name. Assign to expose results to downstream blocks.",
            Example: "Output[\"result\"] = 42;"),
        new(
            Name: nameof(CSharpScriptContext.Logger),
            TypeName: "ILogger",
            Description: "Logs from the script, attributed to the workflow execution.",
            Example: "Logger.LogInformation(\"Hello from script\");"),
        new(
            Name: nameof(CSharpScriptContext.CancellationToken),
            TypeName: "CancellationToken",
            Description: "The execution's cancellation token. Pass it to async calls so the script stops promptly when the run is cancelled.",
            Example: "await Task.Delay(1000, CancellationToken);"),
        new(
            Name: nameof(CSharpScriptContext.Host),
            TypeName: "IScriptHostServices",
            Description: "The curated, typed host facade: control devices, activate scenes, trigger workflows, read/write helpers, send notifications, and more — all authorized as the workflow owner.",
            Example: "var devices = await Host.ListDevicesAsync();"),
    ];
}

/// <summary>A global a workflow C# script sees, as the script editor describes it.</summary>
/// <param name="Name">The name the script uses.</param>
/// <param name="TypeName">The type, as C# source names it.</param>
/// <param name="Description">What the global is for.</param>
/// <param name="Example">A line of script that uses it, or null.</param>
public sealed record CSharpScriptGlobal(string Name, string TypeName, string Description, string? Example);
