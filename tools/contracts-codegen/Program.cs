using Reeve.ContractsCodegen;

if (args.Length != 1 || args[0] is not ("generate" or "check"))
{
    await Console.Error.WriteLineAsync("Usage: dotnet run --project tools/contracts-codegen -c Release -- <generate|check>");
    await Console.Error.WriteLineAsync("  generate  Write the canonical capability catalog.");
    await Console.Error.WriteLineAsync("  check     Regenerate in memory and compare with the committed file. Exit 0 if equal, 1 on drift.");
    return 2;
}

var repoRoot = FindRepoRoot();
var relativePath = BackendEmitter.GeneratedRelativePath;
var content = BackendEmitter.Emit(CanonicalModel.BuildCatalog());
var absolutePath = Path.Combine(repoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

if (args[0] == "generate")
{
    Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);
    await File.WriteAllTextAsync(absolutePath, content);
    Console.WriteLine($"WROTE: {relativePath} ({content.Length} bytes)");
    return 0;
}

if (!File.Exists(absolutePath))
{
    await Console.Error.WriteLineAsync($"FAIL: {relativePath} is missing. Run `dotnet run --project tools/contracts-codegen -c Release -- generate` and commit.");
    return 1;
}

if (!string.Equals(NormalizeNewlines(await File.ReadAllTextAsync(absolutePath)), NormalizeNewlines(content), StringComparison.Ordinal))
{
    await Console.Error.WriteLineAsync($"FAIL: {relativePath} does not match the canonical model in Reeve.Contracts. Run `dotnet run --project tools/contracts-codegen -c Release -- generate` and commit.");
    return 1;
}

Console.WriteLine($"OK: {relativePath} is up to date.");
return 0;

static string NormalizeNewlines(string text) => text.Replace("\r\n", "\n");

static string FindRepoRoot()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, "Reeve.Sdk.slnx")))
        {
            return dir.FullName;
        }
    }

    throw new InvalidOperationException(
        "Reeve.Sdk.slnx was not found above the tool's directory. Run the tool with `dotnet run --project tools/contracts-codegen` from the repository, without --output.");
}
