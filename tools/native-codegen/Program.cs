using Reeve.NativeCodegen;

if (args.Length != 1 || args[0] is not ("generate" or "check"))
{
    await Console.Error.WriteLineAsync("Usage: dotnet run --project tools/native-codegen -c Release -- <generate|check>");
    await Console.Error.WriteLineAsync("  generate  Write the files of the native plugin contract under native/.");
    await Console.Error.WriteLineAsync("  check     Regenerate in memory and compare with the committed files. Exit 0 if equal, 1 on drift.");
    return 2;
}

var native = Path.Combine(FindRepoRoot(), "native");
var header = await ReadAsync("include/reeve.h");
var readme = await ReadAsync("README.md");

(string Path, string Content)[] files =
[
    ("operations.json", OperationsJson.Emit(CHeader.ReadAbi(header))),
    ("include/reeve.h", CHeader.WithOperations(header)),
    ("stub/reeve.c", CHeader.EmitStub(header)),
    ("README.md", Readme.WithGeneratedParts(readme, await ReadAsync("example/plugin.c"))),
    ("devices.md", Devices.WithKeys(await ReadAsync("devices.md"))),
];

if (args[0] == "generate")
{
    foreach (var (path, content) in files)
    {
        var absolutePath = Path.Combine(native, path);
        Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);
        await File.WriteAllTextAsync(absolutePath, content);
        Console.WriteLine($"WROTE: native/{path}");
    }

    return 0;
}

var stale = 0;
foreach (var (path, content) in files)
{
    if (await ReadAsync(path) == content)
    {
        Console.WriteLine($"OK: native/{path} is up to date.");
        continue;
    }

    stale++;
    await Console.Error.WriteLineAsync($"FAIL: native/{path} does not match its sources (Reeve.PluginNative, the device records of Reeve.Contracts, reeve.h and example/plugin.c). Run `dotnet run --project tools/native-codegen -c Release -- generate` and commit.");
}

return stale == 0 ? 0 : 1;

async Task<string> ReadAsync(string path)
{
    var absolutePath = Path.Combine(native, path);
    return File.Exists(absolutePath) ? (await File.ReadAllTextAsync(absolutePath)).Replace("\r\n", "\n") : "";
}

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
        "Reeve.Sdk.slnx was not found above the tool's directory. Run the tool with `dotnet run --project tools/native-codegen` from the repository, without --output.");
}
