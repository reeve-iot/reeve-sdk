using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Reeve.PluginNative;

namespace Reeve.NativeCodegen;

internal static class OperationsJson
{
    private static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Emit(int abi)
    {
        var documentation = new Documentation();
        var exporter = new SchemaExporter(documentation);
        var errorCodes = Constant.ErrorCodes(documentation).ToList();
        var document = new JsonObject
        {
            ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
            ["abi"] = abi,
            ["operations"] = new JsonArray([.. NativeOperations.All.Select(operation => Operation(operation, exporter))]),
            ["facts"] = exporter.Reference(typeof(NativePluginFacts)),
            ["error"] = exporter.Reference(typeof(NativeError)),
            ["errorCodes"] = List(errorCodes, "code"),
            ["errorDetails"] = new JsonObject(errorCodes
                .Where(code => code.Details is not null)
                .Select(code => KeyValuePair.Create(code.Value, (JsonNode?)exporter.Reference(code.Details!)))),
            ["services"] = List(Constant.Services(documentation), "name"),
            ["tokens"] = new JsonObject(Constant.Tokens(documentation)
                .Select(tokens => KeyValuePair.Create(tokens.Key, (JsonNode?)List(tokens.Value, "value")))),
        };
        document["$defs"] = exporter.Definitions;
        return document.ToJsonString(Format) + "\n";
    }

    private static JsonObject Operation(NativeOperation operation, SchemaExporter exporter)
    {
        var json = new JsonObject
        {
            ["name"] = operation.Name,
            ["direction"] = operation.Direction.ToString().ToLowerInvariant(),
            ["scopes"] = new JsonArray([.. Scopes(operation).Select(scope => (JsonNode)scope)]),
            ["since"] = operation.Since,
            ["summary"] = operation.Summary,
            ["request"] = exporter.Reference(operation.RequestInfo.Type),
            ["response"] = exporter.Reference(operation.ResponseInfo.Type),
        };
        if (operation == NativeOperations.BlockExecute || operation == NativeOperations.BlockSecret)
        {
            json["errorDetails"] = exporter.Reference(typeof(BlockFailureDetails));
        }

        return json;
    }

    public static IEnumerable<string> Scopes(NativeOperation operation) =>
        new[] { NativeScopes.Instance, NativeScopes.Type, NativeScopes.Run }
            .Where(scope => operation.Scopes.HasFlag(scope))
            .Select(scope => scope.ToString().ToLowerInvariant());

    private static JsonArray List(IEnumerable<Constant> constants, string name) =>
        new([.. constants.Select(constant => new JsonObject { [name] = constant.Value, ["description"] = constant.Description })]);
}
