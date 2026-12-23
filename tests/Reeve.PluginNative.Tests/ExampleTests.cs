using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using AwesomeAssertions;

namespace Reeve.PluginNative.Tests;

public sealed class ExampleTests
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Examples");

    private static readonly Dictionary<string, JsonTypeInfo> Records = NativeOperations.All
        .SelectMany(operation => new[] { operation.RequestInfo, operation.ResponseInfo })
        .Concat(
        [
            NativeJson.Info<NativePluginFacts>(),
            NativeJson.Info<NativeError>(),
            NativeJson.Info<BlockFailureDetails>(),
            NativeJson.Info<PermissionDeniedDetails>(),
            NativeJson.Info<LimitReachedDetails>(),
            NativeJson.Info<PeerAmbiguousDetails>(),
            NativeJson.Info<ConnectionUnavailableDetails>(),
            NativeJson.Info<ConnectionFailedDetails>(),
            NativeJson.Info<WorkflowRefusedDetails>(),
            NativeJson.Info<WorkflowParkedDetails>(),
        ])
        .DistinctBy(info => info.Type)
        .ToDictionary(info => info.Type.Name);

    public static TheoryData<string> Files() =>
        new(Directory.EnumerateFiles(Folder, "*.json").Select(file => Path.GetFileNameWithoutExtension(file)));

    public static TheoryData<string> RecordNames() => new(Records.Keys);

    [Theory]
    [MemberData(nameof(Files))]
    public void An_example_keeps_every_member_through_its_record(string file)
    {
        var info = Records[file.Split('.')[0]];
        var example = Read(file);

        var written = JsonSerializer.SerializeToElement(example.Deserialize(info), info);

        JsonElement.DeepEquals(written, example).Should().BeTrue("the record writes {0} for {1}", written, example);
    }

    [Theory]
    [MemberData(nameof(RecordNames))]
    public void The_examples_of_a_record_show_all_its_members(string record)
    {
        var shown = Directory.EnumerateFiles(Folder, record + ".*")
            .SelectMany(file => Read(Path.GetFileNameWithoutExtension(file)).EnumerateObject())
            .Select(member => member.Name);

        shown.Distinct().Should().BeEquivalentTo(Records[record].Properties.Select(property => property.Name));
    }

    private static JsonElement Read(string file) =>
        JsonElement.Parse(File.ReadAllText(Path.Combine(Folder, file + ".json")));
}
