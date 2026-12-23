using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Reeve.PluginDev;

internal static class TestCommand
{
    public static async Task<int> RunAsync(string[] args, ILogger log)
    {
        var parsed = CommandLineArgs.Parse(args);
        var projectPath = Path.GetFullPath(parsed.Require("project"));
        var manifestPath = Path.Combine(projectPath, "reeve-plugin.json");
        if (File.Exists(manifestPath) && NativeBuilds.AreDeclaredIn(manifestPath))
        {
            if (File.Exists(Path.Combine(projectPath, "Cargo.toml"))) return await RunAsync("cargo", ["test"], projectPath, log);
            log.LogError("{Path} holds a native plugin without a Cargo.toml. Run its tests with its own build tool.", projectPath);
            return 2;
        }

        var testsPath = Path.Combine(projectPath, "tests");
        if (!Directory.Exists(testsPath))
        {
            log.LogError("Tests folder not found: {Path}. Expected sibling 'tests/' next to the plugin csproj.", testsPath);
            return 2;
        }

        return await RunAsync("dotnet", ["test", testsPath], Environment.CurrentDirectory, log);
    }

    private static async Task<int> RunAsync(string file, string[] arguments, string directory, ILogger log)
    {
        log.LogInformation("Running {Command} in {Path}.", $"{file} {string.Join(' ', arguments)}", directory);
        var psi = new ProcessStartInfo(file, arguments)
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException($"Failed to start {file}.");
        proc.OutputDataReceived += (_, e) => { if (e.Data is not null) Console.WriteLine(e.Data); };
        proc.ErrorDataReceived += (_, e) => { if (e.Data is not null) Console.Error.WriteLine(e.Data); };
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        await proc.WaitForExitAsync();
        return proc.ExitCode;
    }
}
