using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Reeve.PluginNative;

namespace Reeve.NativeCodegen;

internal static partial class CHeader
{
    public static int ReadAbi(string header) =>
        int.Parse(Abi().Match(header).Groups[1].Value, CultureInfo.InvariantCulture);

    public static string WithOperations(string header) =>
        Section.Replace(
            header,
            "/* <operations> */",
            "/* </operations> */",
            $"/* Asked of the plugin. */\n{Defines(NativeOperationDirection.Plugin)}\n/* Asked of the host. */\n{Defines(NativeOperationDirection.Host)}");

    public static string EmitStub(string header)
    {
        var stub = new StringBuilder(
            """
            /*
             * The stub of libreeve.so.1 that a native plugin links against. Generated from include/reeve.h by tools/native-codegen;
             * do not edit it.
             *
             * Only the linker reads it, for the names. The functions do nothing and their signatures say nothing: a program is
             * compiled against include/reeve.h and runs with the library of the host.
             */

            """);
        foreach (Match function in Function().Matches(header))
        {
            stub.Append(CultureInfo.InvariantCulture, $"void {function.Groups[1].Value}(void) {{}}\n");
        }

        return stub.ToString();
    }

    private static string Defines(NativeOperationDirection direction) =>
        string.Concat(NativeOperations.All
            .Where(operation => operation.Direction == direction)
            .Select(operation => $"#define REEVE_OP_{operation.Name.ToUpperInvariant().Replace('.', '_')} \"{operation.Name}\"\n"));

    [GeneratedRegex(@"^#define REEVE_ABI (\d+)$", RegexOptions.Multiline)]
    private static partial Regex Abi();

    [GeneratedRegex(@"^[a-z][\w *]*\b(reeve_\w+)\(", RegexOptions.Multiline)]
    private static partial Regex Function();
}
