using System.Text.Json;
using Microsoft.Extensions.Logging;
using Reeve.Workloads.Abstractions.Contracts;
using Reeve.Workloads.Abstractions.Contracts.Deployment;
using Reeve.Workloads.Abstractions.Rendering;
using Reeve.Workloads.Core.Rendering;
using Reeve.Workloads.Manifest;
using Reeve.Workloads.Providers.Docker;
using Reeve.Workloads.Providers.Docker.Rendering;
using Reeve.Workloads.Providers.Kubernetes;
using Reeve.Workloads.Providers.Kubernetes.Rendering;
using Reeve.Workloads.Providers.Manual;
using Reeve.PluginDeployment;

namespace Reeve.PluginDev;

public static class DeployCommand
{
    public const string PlaceholderToken = "rwt_PLACEHOLDER";

    public static Task<int> RunAsync(string[] args, ILogger log)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("Usage: reeve-plugindev deploy <validate|render> <manifest> [options]. Run with --help for details.");
            return Task.FromResult(2);
        }

        var verb = args[0];
        var rest = args[1..];
        return verb switch
        {
            "validate" => Task.FromResult(RunValidate(rest)),
            "render" => Task.FromResult(RunRender(rest)),
            _ => UnknownVerb(verb),
        };
    }

    private static Task<int> UnknownVerb(string verb)
    {
        Console.Error.WriteLine($"Unknown 'deploy' verb '{verb}'. Expected 'validate' or 'render'.");
        return Task.FromResult(2);
    }


    private static int RunValidate(string[] args)
    {
        var parsed = CommandLineArgs.Parse(args);
        var manifestPath = ResolveManifestArg(args, parsed);
        if (manifestPath is null)
        {
            Console.Error.WriteLine("Missing manifest. Usage: reeve-plugindev deploy validate <manifest> [--schema <path>].");
            return 2;
        }

        DeployManifestLoader.DeploymentSection section;
        try
        {
            section = DeployManifestLoader.Load(Path.GetFullPath(manifestPath));
        }
        catch (DeployManifestException ex)
        {
            Console.Error.WriteLine($"FAIL: {ex.Message}");
            return 1;
        }

        DeploymentManifestParser.Parse(section.Element, ReeveManifestExtensionValidator.Registered, out var parserErrors);

        var schemaPath = parsed.GetValueOrDefault("schema");
        SchemaOutcome schema;
        try
        {
            schema = ValidateAgainstSchema(section.Element, schemaPath);
        }
        catch (DeployManifestException ex)
        {
            Console.Error.WriteLine($"FAIL: {ex.Message}");
            return 1;
        }

        var ok = parserErrors.Count == 0 && schema.IsValid;

        Console.WriteLine($"Validating {section.Description} ({manifestPath})");
        Console.WriteLine($"  schema: {schema.SchemaSource}");
        Console.WriteLine();

        if (ok)
        {
            Console.WriteLine("PASS — the deployment section is valid (strict parser + published schema agree).");
            return 0;
        }

        Console.WriteLine("FAIL — the deployment section is invalid:");
        Console.WriteLine();

        if (parserErrors.Count > 0)
        {
            Console.WriteLine($"  Strict parser ({parserErrors.Count} problem(s)):");
            foreach (var e in parserErrors)
            {
                Console.WriteLine($"    - [{e.Code}] {e.Path}: {e.Message}");
            }
        }

        if (!schema.IsValid)
        {
            Console.WriteLine($"  JSON Schema ({schema.Failures.Count} keyword failure(s)):");
            foreach (var f in schema.Failures)
            {
                Console.WriteLine($"    - {f}");
            }
        }

        return 1;
    }

    public readonly record struct SchemaOutcome(bool IsValid, IReadOnlyList<string> Failures, string SchemaSource);

    public static SchemaOutcome ValidateDeploymentAgainstSchema(JsonElement deployment, string? schemaPathOverride = null)
        => ValidateAgainstSchema(deployment, schemaPathOverride);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Corvus.Text.Json.Validator.JsonSchema> SchemaCache = new();

    private static SchemaOutcome ValidateAgainstSchema(JsonElement deployment, string? schemaPathOverride)
    {
        string schemaText;
        string source;
        if (!string.IsNullOrEmpty(schemaPathOverride))
        {
            var full = Path.GetFullPath(schemaPathOverride);
            if (!File.Exists(full))
            {
                throw new DeployManifestException($"Schema file not found: {full}");
            }

            schemaText = File.ReadAllText(full);
            source = full;
        }
        else
        {
            schemaText = DeploymentSchemas.Deployment;
            source = "embedded deployment.schema.json (published)";
        }

        var schema = SchemaCache.GetOrAdd(schemaText, SchemaEvaluator.Build);
        var result = schema.Evaluate(deployment);

        var failures = result.Failures
            .Select(f => $"{f.InstanceLocation}: {f.Keyword} = {f.Message}")
            .ToList();

        return new SchemaOutcome(result.IsValid, failures, source);
    }


    private sealed record RenderPlan(
        WorkloadArtifactFormatId Format,
        WorkloadProviderId Provider,
        string ProviderLabel,
        IReadOnlyList<WorkloadManifest> Workloads,
        string GatewayUrl,
        string PluginTypeId,
        bool RevealToken,
        IReadOnlyDictionary<string, string?> OperatorValues);

    private static int RunRender(string[] args)
    {
        var parsed = CommandLineArgs.Parse(args);
        if (PlanRender(args, parsed, out var plan) is { } exitCode)
        {
            return exitCode;
        }

        Render(plan!, parsed.GetValueOrDefault("out"));
        return 0;
    }

    private static int? PlanRender(string[] args, IReadOnlyDictionary<string, string> parsed, out RenderPlan? plan)
    {
        plan = null;
        var manifestPath = ResolveManifestArg(args, parsed);
        if (manifestPath is null)
        {
            Console.Error.WriteLine(
                "Missing manifest. Usage: reeve-plugindev deploy render <manifest> --provider kubernetes|compose|manual [--out <dir>].");
            return 2;
        }

        var providerArg = parsed.GetValueOrDefault("provider") ?? parsed.GetValueOrDefault("format");
        if (string.IsNullOrEmpty(providerArg))
        {
            Console.Error.WriteLine("Missing --provider. Expected one of: kubernetes, compose, manual.");
            return 2;
        }

        if (!TryMapProvider(providerArg, out var format, out var provider, out var providerLabel))
        {
            Console.Error.WriteLine($"Unknown --provider '{providerArg}'. Expected one of: kubernetes, compose, manual.");
            return 2;
        }

        if (LoadDeployment(manifestPath, out var workloads) is { } loadExit)
        {
            return loadExit;
        }

        var rawGatewayUrl = parsed.GetValueOrDefault("gateway-url") ?? DeploySpecBuilder.PlaceholderGatewayUrl;
        var gatewayUrl = WorkloadGatewayRoute.TryParseBase(rawGatewayUrl, out var parsedGatewayUrl) ? parsedGatewayUrl.ToString() : rawGatewayUrl;
        var pluginTypeId = parsed.GetValueOrDefault("plugin-type-id") ?? DeploySpecBuilder.DefaultPluginTypeId;
        var revealToken = parsed.ContainsKey("reveal-token");

        IReadOnlyDictionary<string, string?> operatorValues;
        try
        {
            operatorValues = ParseParams(parsed.GetValueOrDefault("params"));
        }
        catch (DeployManifestException ex)
        {
            Console.Error.WriteLine($"FAIL: {ex.Message}");
            return 1;
        }

        plan = new RenderPlan(format, provider, providerLabel, workloads!, gatewayUrl, pluginTypeId, revealToken, operatorValues);
        return null;
    }

    private static int? LoadDeployment(string manifestPath, out IReadOnlyList<WorkloadManifest>? workloads)
    {
        workloads = null;
        DeployManifestLoader.DeploymentSection section;
        try
        {
            section = DeployManifestLoader.Load(Path.GetFullPath(manifestPath));
        }
        catch (DeployManifestException ex)
        {
            Console.Error.WriteLine($"FAIL: {ex.Message}");
            return 1;
        }

        var deployment = DeploymentManifestParser.Parse(section.Element, ReeveManifestExtensionValidator.Registered, out var parserErrors);
        if (parserErrors.Count > 0 || deployment is null)
        {
            Console.Error.WriteLine("FAIL — the deployment section is invalid; run 'deploy validate' for details. Problems:");
            foreach (var e in parserErrors)
            {
                Console.Error.WriteLine($"  - [{e.Code}] {e.Path}: {e.Message}");
            }

            return 1;
        }

        workloads = deployment.Workloads;
        return null;
    }

    private static void Render(RenderPlan plan, string? outDir)
    {
        var options = new WorkloadArtifactRenderOptions
        {
            RevealedCredentials = plan.RevealToken
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    [ReeveCredentials.GatewayToken] = PlaceholderToken,
                }
                : new Dictionary<string, string>(StringComparer.Ordinal),
            ExternalSecretMode = !plan.RevealToken,
        };

        var registry = BuildRendererRegistry();

        if (!string.IsNullOrEmpty(outDir))
        {
            Directory.CreateDirectory(outDir);
        }

        var workloads = plan.Workloads;
        Console.WriteLine($"Rendering {workloads.Count} workload(s) as provider '{plan.ProviderLabel}' ({plan.Format}).");
        Console.WriteLine($"  gateway-url: {plan.GatewayUrl}");
        Console.WriteLine($"  token:       {(plan.RevealToken ? $"{PlaceholderToken} (author placeholder — NOT a real token)" : "external-secret mode (no token emitted)")}");
        Console.WriteLine();

        var trustedCaCertificates = TrustedCaBundle.Normalize(
            Environment.GetEnvironmentVariable("Tls__TrustedCaCertificates"));
        foreach (var workload in workloads.OrderBy(w => w.Id, StringComparer.Ordinal))
        {
            var spec = DeploySpecBuilder.Build(workload, workloads, plan.Provider, plan.GatewayUrl, plan.PluginTypeId, plan.OperatorValues, trustedCaCertificates);
            var rendered = registry.Render(plan.Format, spec, options);

            Console.WriteLine($"# ---- workload '{workload.Id}' ({plan.Format}) ----");
            if (!string.IsNullOrEmpty(outDir))
            {
                WriteArtifacts(outDir, workload.Id, plan.Format, rendered);
            }
            else
            {
                PrintArtifacts(rendered);
            }

            PrintNotes(rendered);
            Console.WriteLine();
        }
    }

    private static void WriteArtifacts(string outDir, string workloadId, WorkloadArtifactFormatId format, RenderedWorkloadArtifact rendered)
    {
        var fileName = $"{workloadId}.{FileExtension(format)}";
        var path = Path.Combine(outDir, fileName);
        File.WriteAllText(path, rendered.PrimaryContent);
        Console.WriteLine($"  wrote {path}");

        if (rendered.SecretOneLiner is not null)
        {
            var secretPath = Path.Combine(outDir, $"{workloadId}.secret.sh");
            File.WriteAllText(secretPath, rendered.SecretOneLiner + Environment.NewLine);
            Console.WriteLine($"  wrote {secretPath} (out-of-band secret one-liner — never commit)");
        }
    }

    private static void PrintArtifacts(RenderedWorkloadArtifact rendered)
    {
        Console.WriteLine(rendered.PrimaryContent);
        if (rendered.SecretOneLiner is not null)
        {
            Console.WriteLine();
            Console.WriteLine("# secret (out-of-band — never commit this into the manifest YAML):");
            Console.WriteLine($"#   {rendered.SecretOneLiner}");
        }
    }

    private static void PrintNotes(RenderedWorkloadArtifact rendered)
    {
        if (rendered.Notes.Count == 0)
        {
            return;
        }

        Console.WriteLine();
        Console.WriteLine("# notes:");
        foreach (var note in rendered.Notes)
        {
            Console.WriteLine($"#   - {note}");
        }
    }

    public static IWorkloadArtifactRendererRegistry BuildRendererRegistry()
    {
        var renderers = new IWorkloadArtifactRenderer[]
        {
            new ComposeArtifactRenderer(),
            new KubernetesArtifactRenderer(),
            new HelmValuesArtifactRenderer(),
            new EnvArtifactRenderer(),
        };
        return new WorkloadArtifactRendererRegistry(renderers);
    }

    public static bool TryMapProvider(
        string arg, out WorkloadArtifactFormatId format, out WorkloadProviderId provider, out string label)
    {
        switch (arg.Trim().ToLowerInvariant())
        {
            case "kubernetes":
            case "k8s":
                format = KubernetesArtifactRenderer.FormatId;
                provider = KubernetesProvider.Id;
                label = "kubernetes";
                return true;
            case "compose":
            case "docker":
                format = ComposeArtifactRenderer.FormatId;
                provider = DockerProvider.Id;
                label = "compose";
                return true;
            case "manual":
            case "helm":
            case "helm-values":
                format = HelmValuesArtifactRenderer.FormatId;
                provider = ManualProvider.Id;
                label = "manual";
                return true;
            case "env":
                format = EnvArtifactRenderer.FormatId;
                provider = ManualProvider.Id;
                label = "env";
                return true;
            default:
                format = default;
                provider = default;
                label = string.Empty;
                return false;
        }
    }

    private static string FileExtension(WorkloadArtifactFormatId format) => format.Value switch
    {
        "compose" => "compose.yaml",
        "kubernetes" => "k8s.yaml",
        "helm-values" => "values.yaml",
        "env" => "env",
        _ => "txt",
    };

    private static Dictionary<string, string?> ParseParams(string? json)
    {
        var map = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(json))
        {
            return map;
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new DeployManifestException($"--params is not valid JSON: {ex.Message}");
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new DeployManifestException("--params must be a JSON object of name → value.");
            }

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                map[prop.Name] = prop.Value.ValueKind switch
                {
                    JsonValueKind.String => prop.Value.GetString(),
                    JsonValueKind.Null => null,
                    _ => prop.Value.GetRawText(),
                };
            }
        }

        return map;
    }

    private static string? ResolveManifestArg(string[] args, IReadOnlyDictionary<string, string> parsed)
    {
        if (parsed.TryGetValue("manifest", out var flagged) && !string.IsNullOrEmpty(flagged))
        {
            return flagged;
        }

        if (args.Length > 0 && !args[0].StartsWith("--", StringComparison.Ordinal))
        {
            return args[0];
        }

        return null;
    }
}
