using System.Reflection;
using Reeve.Contracts;
using Reeve.PluginNative;

namespace Reeve.NativeCodegen;

internal sealed record Constant(string Value, string? Description, Type? Details)
{
    public static IEnumerable<Constant> ErrorCodes(Documentation documentation) =>
        Of(typeof(NativeErrorCodes), documentation);

    public static IEnumerable<Constant> Services(Documentation documentation) =>
        Of(typeof(NativeServices), documentation);

    public static IEnumerable<KeyValuePair<string, List<Constant>>> Tokens(Documentation documentation) =>
        typeof(DeviceEventTypeTokens).Assembly.GetExportedTypes()
            .Where(type => type is { IsAbstract: true, IsSealed: true } && type.Name.EndsWith("Tokens", StringComparison.Ordinal))
            .OrderBy(type => type.Name, StringComparer.Ordinal)
            .Select(type => KeyValuePair.Create(type.Name, Of(type, documentation).ToList()))
            .Where(tokens => tokens.Value.Count > 0);

    private static IEnumerable<Constant> Of(Type type, Documentation documentation) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => new Constant(
                (string)field.GetRawConstantValue()!,
                documentation.OfField(field),
                type.Assembly.GetType($"{type.Namespace}.{field.Name}Details")));
}
