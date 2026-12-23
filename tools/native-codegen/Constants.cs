using System.Reflection;
using Reeve.PluginNative;

namespace Reeve.NativeCodegen;

internal sealed record Constant(string Value, string? Description, Type? Details)
{
    public static IEnumerable<Constant> ErrorCodes(Documentation documentation) =>
        Of(typeof(NativeErrorCodes), documentation);

    public static IEnumerable<Constant> Services(Documentation documentation) =>
        Of(typeof(NativeServices), documentation);

    private static IEnumerable<Constant> Of(Type type, Documentation documentation) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => new Constant(
                (string)field.GetRawConstantValue()!,
                documentation.OfField(field),
                type.Assembly.GetType($"{type.Namespace}.{field.Name}Details")));
}
