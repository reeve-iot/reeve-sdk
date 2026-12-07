using Reeve.ContractsCodegen;

if (args.Length != 1 || args[0] is not ("generate" or "check"))
{
    Console.Error.WriteLine("Usage: dotnet run --project tools/contracts-codegen -c Release -- <generate|check>");
    Console.Error.WriteLine("  generate  Write the canonical capability catalog.");
    Console.Error.WriteLine("  check     Regenerate in memory and compare with the committed file. Exit 0 if equal, 1 on drift.");
    return 2;
}

var repoRoot = FindRepoRoot();
var relativePath = BackendEmitter.GeneratedRelativePath;
var content = BackendEmitter.Emit(CanonicalModel.BuildCatalog());
var absolutePath = Path.Combine(repoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

if (args[0] == "generate")
{
    Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);
    File.WriteAllText(absolutePath, content);
    Console.WriteLine($"WROTE: {relativePath} ({content.Length} bytes)");
    return 0;
}

if (!File.Exists(absolutePath))
{
    Console.Error.WriteLine($"FAIL: {relativePath} is missing. Run `dotnet run --project tools/contracts-codegen -c Release -- generate` and commit.");
    return 1;
}

if (!string.Equals(NormalizeNewlines(File.ReadAllText(absolutePath)), NormalizeNewlines(content), StringComparison.Ordinal))
{
    Console.Error.WriteLine($"FAIL: {relativePath} does not match the canonical model in Reeve.Contracts. Run `dotnet run --project tools/contracts-codegen -c Release -- generate` and commit.");
    return 1;
}

Console.WriteLine($"OK: {relativePath} is up to date.");
return 0;

static string NormalizeNewlines(string text) => text.Replace("\r\n", "\n");

static string FindRepoRoot()
{
    foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
    {
        for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Reeve.Sdk.slnx")))
            {
                return dir.FullName;
            }
        }
    }

    throw new InvalidOperationException("Could not locate the repository root: Reeve.Sdk.slnx was not found.");
}
