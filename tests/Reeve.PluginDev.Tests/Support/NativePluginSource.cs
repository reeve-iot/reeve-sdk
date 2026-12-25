using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Reeve.Tests.Shared;

namespace Reeve.PluginDev.TestSupport;

internal sealed class NativePluginSource
{
    private const string Manifest = """
        {
          "pluginTypeId": "acme-lamp",
          "displayName": "Acme Lamp",
          "version": "1.0.0",
          "executable": "acme-lamp",
          "minSdkVersion": "1.14.0",
          "permissions": ["http.outbound"],
          "hosts": ["*"],
          "declared": {
            "schemaVersion": 1,
            "factory": {
              "displayName": "Acme Lamp",
              "description": "Lamps of Acme on the local network.",
              "category": "Input",
              "configurationSchema": [
                { "name": "address", "label": "Address", "type": "Text", "required": true, "sensitive": false, "defaultValue": null, "description": "The address of the lamp.", "options": null }
              ],
              "discoveryMatchers": [],
              "requestedPermissions": ["http.outbound"],
              "requestedDeviceTypes": [],
              "requestedHosts": ["*"],
              "supportsConfigFlow": false
            },
            "parts": {
              "blocks": [
                {
                  "blockTypeId": "acme.pulse",
                  "displayName": "Pulse",
                  "description": "Switches a lamp on for a time.",
                  "category": "Devices",
                  "inputs": [
                    { "name": "Seconds", "displayName": "Seconds", "type": "Number", "isRequired": true, "allowedValues": null, "scopeVariables": [], "sensitive": false }
                  ],
                  "outputs": [],
                  "configurationSchema": [],
                  "isIdempotent": false,
                  "isPrivileged": false,
                  "source": null,
                  "hasDynamicPorts": false,
                  "supportsDeclaredOutputs": false,
                  "declaredOutputsCollect": false,
                  "typeParameters": [],
                  "subCanvases": [],
                  "onlyDrivesItsSubCanvases": false,
                  "canSuspend": false,
                  "portsAreResolvedElsewhere": false,
                  "runsWorkflowFrom": null
                }
              ],
              "alertSubscribers": []
            }
          }
        }
        """;

    public const string Executable = "acme-lamp";

    public NativePluginSource()
    {
        Root = Directory.CreateTempSubdirectory("native-plugin-").FullName;
        Output = Path.Combine(Root, "packed");
        ManifestPath = Path.Combine(Root, "reeve-plugin.json");
        File.WriteAllText(ManifestPath, Manifest);
        foreach (var platform in new[] { "linux-x64", "linux-arm64" })
        {
            Directory.CreateDirectory(BuildOf(platform));
            File.WriteAllBytes(Path.Combine(BuildOf(platform), Executable), NativePrograms.ForPlugin(platform));
        }
    }

    public string Root { get; }
    public string Output { get; }
    public string ManifestPath { get; }

    public string[] BothBuilds => ["--build", $"linux-x64={BuildOf("linux-x64")}", "--build", $"linux-arm64={BuildOf("linux-arm64")}"];

    public string BuildOf(string platform) => Path.Combine(Root, "build", platform);

    public string PackedBuildOf(string platform) => Path.Combine(Output, platform);

    public void Edit(Action<JsonObject> edit)
    {
        var manifest = JsonNode.Parse(File.ReadAllText(ManifestPath))!.AsObject();
        edit(manifest);
        File.WriteAllText(ManifestPath, manifest.ToJsonString());
    }

    public void NeedsPython(string python, string floor = "1.15.0") => Edit(manifest =>
    {
        manifest["python"] = JsonNode.Parse(python);
        manifest["minSdkVersion"] = floor;
    });

    public void Add(string platform, string path, byte[] content)
    {
        var file = Path.Combine(BuildOf(platform), path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, content);
    }

    public Task<(int ExitCode, string Error)> PackAsync(params string[] signing) =>
        PackWithAsync([.. BothBuilds, .. signing.Length == 0 ? ["--unsigned"] : signing]);

    public Task<(int ExitCode, string Error)> PackWithAsync(params string[] arguments) =>
        CaptureAsync(() => PackCommand.RunAsync(["--manifest", ManifestPath, "--out", Output, .. arguments], NullLogger.Instance), Console.Error, Console.SetError);

    public static Task<(int ExitCode, string Output)> ValidateAsync(string manifest, params string[] arguments) =>
        CaptureAsync(() => ValidateCommand.RunAsync(["--manifest", manifest, "--sdk-version", "1.14.0", .. arguments], NullLogger.Instance, NullLoggerFactory.Instance), Console.Out, Console.SetOut);

    private static async Task<(int ExitCode, string Text)> CaptureAsync(Func<Task<int>> run, TextWriter previous, Action<TextWriter> redirect)
    {
        var captured = new StringWriter();
        redirect(captured);
        try { return (await run(), captured.ToString()); }
        finally { redirect(previous); }
    }
}
