using Reeve.PluginNative;

namespace Reeve.NativeCodegen;

internal static class Readme
{
    public static string WithGeneratedParts(string readme, string example)
    {
        var documentation = new Documentation();
        readme = Replace(readme, "example", $"```c\n{example}```\n");
        readme = Replace(readme, "error-codes", Table.Of(
            ["Code", "When"],
            Constant.ErrorCodes(documentation).Select(code => new[] { $"`{code.Value}`", code.Description! })));
        readme = Replace(readme, "services", Table.Of(
            ["Service", "Operations"],
            Constant.Services(documentation).Select(service => new[] { $"`{service.Value}`", service.Description! })));
        readme = Replace(readme, "plugin-operations", Operations(NativeOperationDirection.Plugin));
        return Replace(readme, "host-operations", Operations(NativeOperationDirection.Host));
    }

    private static string Replace(string readme, string name, string content) =>
        Section.Replace(readme, $"<!-- <{name}> -->", $"<!-- </{name}> -->", content);

    private static string Operations(NativeOperationDirection direction) => Table.Of(
        ["Operation", "`reeve_host`", "Request", "Answer", "Since", "What it does"],
        NativeOperations.All.Where(operation => operation.Direction == direction).Select(operation => new[]
        {
            $"`{operation.Name}`",
            operation.Scopes == NativeScopes.Any ? "any" : string.Join(", ", OperationsJson.Scopes(operation)),
            Record(operation.RequestInfo.Type),
            Record(operation.ResponseInfo.Type),
            operation.Since,
            operation.Summary,
        }));

    private static string Record(Type type) => type == typeof(Empty) ? "`{}`" : $"`{type.Name}`";
}
