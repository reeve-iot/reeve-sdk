using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using AwesomeAssertions;

namespace Reeve.PluginNative.Tests;

public sealed class ExampleTests
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Examples");

    private static readonly Dictionary<string, JsonTypeInfo> Records = NativeOperations.All
        .SelectMany(operation => new[] { operation.RequestInfo, operation.ResponseInfo })
        .Append(NativeJson.Info<NativePluginFacts>())
        .Append(NativeJson.Info<NativeError>())
        .DistinctBy(info => info.Type)
        .ToDictionary(info => info.Type.Name);

    public static TheoryData<string> Names() =>
        new(Directory.EnumerateFiles(Folder, "*.json").Select(file => Path.GetFileNameWithoutExtension(file)));

    [Theory]
    [MemberData(nameof(Names))]
    public void An_example_keeps_every_member_through_its_record(string name)
    {
        var example = JsonElement.Parse(File.ReadAllText(Path.Combine(Folder, name + ".json")));

        var written = JsonSerializer.SerializeToElement(example.Deserialize(Records[name]), Records[name]);

        JsonElement.DeepEquals(written, example).Should().BeTrue("the record writes {0} for {1}", written, example);
    }
}
