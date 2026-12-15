using System.Reflection;
using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;
using Reeve.PluginAbstractions;

namespace Reeve.Contracts.Tests.Scripting;

public sealed class CSharpScriptEnvironmentTests
{
    private static readonly ScriptOptions Options = ScriptOptions.Default
        .WithReferences(CSharpScriptEnvironment.ReferencedAssemblies)
        .WithImports(CSharpScriptEnvironment.Imports);

    public static TheoryData<string> GlobalExamples()
    {
        var examples = new TheoryData<string>();
        foreach (var global in CSharpScriptEnvironment.Globals)
        {
            examples.Add(global.Name);
        }

        return examples;
    }

    [Theory]
    [MemberData(nameof(GlobalExamples))]
    public void The_example_of_every_global_compiles_in_the_environment(string name)
    {
        var global = CSharpScriptEnvironment.Globals.Single(candidate => candidate.Name == name);

        Errors(global.Example!).Should().BeEmpty();
    }

    [Fact]
    public void Every_global_is_a_member_of_the_script_context()
    {
        var members = typeof(CSharpScriptContext)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(property => property.Name);

        CSharpScriptEnvironment.Globals.Select(global => global.Name).Should().BeEquivalentTo(members);
    }

    [Fact]
    public void A_script_names_host_records_and_port_references_by_their_short_names()
    {
        const string code = """
            var device = (DeviceRef)Input["device"];
            var room = (RoomRef)Input["room"];
            DeviceDetail detail = await Host.GetDeviceAsync(device.Id, CancellationToken);
            IReadOnlyCollection<Room> rooms = await Host.ListRoomsAsync(CancellationToken);
            IReadOnlyCollection<SceneSummary> scenes = await Host.GetScenesAsync(CancellationToken);
            Output["sameRoom"] = detail.RoomId == room.Id && rooms.Any(candidate => candidate.Id == room.Id) && scenes.Count >= 0;
            Output["payload"] = JsonSerializer.SerializeToElement(new { detail.Id });
            """;

        Errors(code).Should().BeEmpty();
    }

    [Fact]
    public void A_script_names_the_types_the_host_hands_it()
    {
        const string code = """
            WorkflowResponse workflow = await Host.GetWorkflowAsync(Guid.NewGuid(), CancellationToken);
            IReadOnlyCollection<WorkflowSummaryResponse> workflows = await Host.ListWorkflowsAsync(CancellationToken);
            System.Net.Http.HttpClient client = Host.CreateHttpClient();
            Output["name"] = workflow.Name + workflows.Count + await client.GetStringAsync("https://example.com", CancellationToken);
            """;

        Errors(code).Should().BeEmpty();
    }

    [Fact]
    public void Every_short_type_name_a_script_imports_names_one_type()
    {
        var imported = CSharpScriptEnvironment.ReferencedAssemblies
            .Concat([typeof(object).Assembly, typeof(Enumerable).Assembly, typeof(List<>).Assembly, typeof(Task).Assembly])
            .Distinct()
            .SelectMany(assembly => assembly.GetExportedTypes())
            .Where(type => !type.IsNested && type.Namespace is { } ns && CSharpScriptEnvironment.Imports.Contains(ns))
            .Select(type => type.FullName!)
            .Distinct()
            .GroupBy(fullName => fullName[(fullName.LastIndexOf('.') + 1)..])
            .Where(group => group.Count() > 1)
            .Select(group => string.Join(", ", group));

        imported.Should().BeEmpty();
    }

    private static IReadOnlyList<string> Errors(string code) =>
        CSharpScript.Create<object>(code, Options, typeof(CSharpScriptContext))
            .Compile()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(diagnostic => diagnostic.ToString())
            .ToArray();
}
