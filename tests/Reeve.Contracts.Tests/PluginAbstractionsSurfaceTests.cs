using System.Reflection;
using AwesomeAssertions;
using Reeve.PluginAbstractions;

namespace Reeve.Contracts.Tests;

public sealed class PluginAbstractionsSurfaceTests
{
    private static readonly string[] SdkAssemblies =
    [
        "Reeve.PluginAbstractions",
        "Reeve.Contracts",
        "Reeve.Adapters.Protocol",
    ];

    private static readonly string[] WorkflowPackageAssemblies =
    [
        "ReeveWorkflow.Abstractions",
    ];

    private static readonly string[] RuntimeAssemblies =
    [
        "System.Private.CoreLib",
        "System.Private.Uri",
        "System.Net.Http",
        "System.Net.Primitives",
        "System.Net.Security",
        "System.Security.Cryptography",
        "System.Text.Json",
    ];

    private static readonly string[] ExtensionsAbstractionsAssemblies =
    [
        "Microsoft.Extensions.Caching.Abstractions",
        "Microsoft.Extensions.Logging.Abstractions",
    ];

    private const BindingFlags Surface =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    [Fact]
    public void The_public_and_protected_surface_reaches_only_sdk_workflow_package_runtime_and_extensions_abstractions_types()
    {
        var allowed = new HashSet<string>(
            [.. SdkAssemblies, .. WorkflowPackageAssemblies, .. RuntimeAssemblies, .. ExtensionsAbstractionsAssemblies],
            StringComparer.Ordinal);
        var walk = new SurfaceWalk(allowed, new HashSet<string>(SdkAssemblies, StringComparer.Ordinal));

        walk.Run(typeof(IPluginHostServices).Assembly);

        string.Join(Environment.NewLine, walk.Violations).Should().BeEmpty(
            "no member of Reeve.PluginAbstractions may reach a type outside {0}", string.Join(", ", allowed.Order()));
    }

    private sealed class SurfaceWalk(HashSet<string> allowed, HashSet<string> sdk)
    {
        private readonly HashSet<Type> _visited = [];

        public List<string> Violations { get; } = [];

        public void Run(Assembly root)
        {
            foreach (var type in root.GetExportedTypes())
                VisitDeclared(type);
        }

        private void VisitDeclared(Type type)
        {
            if (!_visited.Add(type))
                return;

            if (type.BaseType is { } baseType)
                Reach(type.FullName!, "base type", baseType);
            foreach (var implemented in type.GetInterfaces())
                Reach(type.FullName!, "interface", implemented);
            if (type.IsGenericTypeDefinition)
                foreach (var argument in type.GetGenericArguments())
                    foreach (var constraint in argument.GetGenericParameterConstraints())
                        Reach(type.FullName!, "generic constraint", constraint);

            foreach (var member in type.GetMembers(Surface))
            {
                if (!IsPublicOrProtected(member))
                    continue;
                var name = $"{type.FullName}.{member.Name}";
                switch (member)
                {
                    case MethodBase method:
                        if (method is MethodInfo info)
                        {
                            Reach(name, "return type", info.ReturnType);
                            foreach (var argument in info.GetGenericArguments())
                                foreach (var constraint in argument.GetGenericParameterConstraints())
                                    Reach(name, "generic constraint", constraint);
                        }

                        foreach (var parameter in method.GetParameters())
                            Reach(name, $"parameter '{parameter.Name}'", parameter.ParameterType);
                        break;
                    case PropertyInfo property:
                        Reach(name, "property type", property.PropertyType);
                        foreach (var parameter in property.GetIndexParameters())
                            Reach(name, $"index parameter '{parameter.Name}'", parameter.ParameterType);
                        break;
                    case FieldInfo field:
                        Reach(name, "field type", field.FieldType);
                        break;
                    case EventInfo @event:
                        Reach(name, "event type", @event.EventHandlerType!);
                        break;
                    case Type nested:
                        VisitDeclared(nested);
                        break;
                }
            }
        }

        private void Reach(string member, string role, Type type)
        {
            if (type.IsByRef || type.IsPointer || type.IsArray)
            {
                Reach(member, role, type.GetElementType()!);
                return;
            }

            if (type.IsGenericParameter)
                return;

            if (type.IsConstructedGenericType)
            {
                foreach (var argument in type.GenericTypeArguments)
                    Reach(member, role, argument);
                type = type.GetGenericTypeDefinition();
            }

            var assembly = type.Assembly.GetName().Name!;
            if (!allowed.Contains(assembly))
            {
                Violations.Add($"{member} reaches {type.FullName} ({role}) from assembly {assembly}");
                return;
            }

            if (sdk.Contains(assembly) && type.IsVisible)
                VisitDeclared(type);
        }

        private static bool IsPublicOrProtected(MemberInfo member) => member switch
        {
            MethodBase method => method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly,
            FieldInfo field => field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly,
            PropertyInfo property => (property.GetMethod ?? property.SetMethod) is { } accessor
                && (accessor.IsPublic || accessor.IsFamily || accessor.IsFamilyOrAssembly),
            EventInfo @event => (@event.AddMethod ?? @event.RemoveMethod) is { } accessor
                && (accessor.IsPublic || accessor.IsFamily || accessor.IsFamilyOrAssembly),
            Type nested => nested.IsNestedPublic || nested.IsNestedFamily || nested.IsNestedFamORAssem,
            _ => false,
        };
    }
}
