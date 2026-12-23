using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Reeve.NativeCodegen;

internal sealed partial class Documentation
{
    private readonly Dictionary<Assembly, Dictionary<string, XElement>> _files = [];

    public string? OfType(Type type) => Text(Member(type, $"T:{Id(type)}")?.Element("summary"), type);

    public string? OfField(FieldInfo field) =>
        Text(Member(field.DeclaringType!, $"F:{Id(field.DeclaringType!)}.{field.Name}")?.Element("summary"), field.DeclaringType!);

    public string? OfProperty(Type type, MemberInfo property)
    {
        var declaring = property.DeclaringType!;
        return Text(Member(declaring, $"P:{Id(declaring)}.{property.Name}")?.Element("summary"), declaring)
            ?? OfParameter(type, property.Name)
            ?? OfParameter(declaring, property.Name);
    }

    private string? OfParameter(Type type, string name) =>
        Text(Member(type, $"T:{Id(type)}")?.Elements("param").FirstOrDefault(element => (string?)element.Attribute("name") == name), type);

    private XElement? Member(Type type, string id)
    {
        if (!_files.TryGetValue(type.Assembly, out var members))
        {
            members = XDocument.Load(Path.ChangeExtension(type.Assembly.Location, ".xml"), LoadOptions.PreserveWhitespace)
                .Descendants("member")
                .ToDictionary(member => (string)member.Attribute("name")!);
            _files.Add(type.Assembly, members);
        }

        return members.GetValueOrDefault(id);
    }

    private static string Id(Type type) => type.FullName!.Replace('+', '.');

    private static string? Text(XElement? element, Type owner)
    {
        var text = element is null ? "" : Whitespace().Replace(Render(element, owner), " ").Trim();
        return text.Length == 0 ? null : text;
    }

    private static string Render(XElement element, Type owner) =>
        string.Concat(element.Nodes().Select(node => node switch
        {
            XText text => text.Value,
            XElement { Name.LocalName: "c" } code => $"`{(owner.GetProperty(code.Value) is null ? code.Value : CamelCase(code.Value))}`",
            XElement { Name.LocalName: "para" } paragraph => $" {Render(paragraph, owner)} ",
            XElement reference when (string?)reference.Attribute("cref") is { } target => $"`{Name(target, owner)}`",
            XElement reference when (string?)reference.Attribute("langword") is { } word => $"`{word}`",
            XElement reference when (string?)reference.Attribute("name") is { } parameter => $"`{CamelCase(parameter)}`",
            XElement other => Render(other, owner),
            _ => "",
        }));

    private static string Name(string target, Type owner)
    {
        var path = target[2..].Split('(')[0].Split('.');
        var name = path[^1];
        if (target[0] is 'F')
        {
            return owner.Assembly.GetType(string.Join('.', path[..^1]))?.GetField(name)?.GetRawConstantValue() as string ?? name;
        }

        if (target[0] is not 'P')
        {
            return name;
        }

        return path[^2] == owner.Name ? CamelCase(name) : $"{path[^2]}.{CamelCase(name)}";
    }

    private static string CamelCase(string name) => JsonNamingPolicy.CamelCase.ConvertName(name);

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
