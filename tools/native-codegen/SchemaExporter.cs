using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Reeve.Contracts.Devices.Canonical;
using Reeve.PluginNative;

namespace Reeve.NativeCodegen;

internal sealed class SchemaExporter(Documentation documentation)
{
    private static readonly Dictionary<Type, string> Scalars = new()
    {
        [typeof(string)] = """{"type":"string"}""",
        [typeof(Guid)] = """{"type":"string","format":"uuid"}""",
        [typeof(DateTimeOffset)] = """{"type":"string","format":"date-time"}""",
        [typeof(Uri)] = """{"type":"string","format":"uri"}""",
        [typeof(byte[])] = """{"type":"string","contentEncoding":"base64"}""",
        [typeof(bool)] = """{"type":"boolean"}""",
        [typeof(byte)] = """{"type":"integer","format":"uint8"}""",
        [typeof(int)] = """{"type":"integer","format":"int32"}""",
        [typeof(long)] = """{"type":"integer","format":"int64"}""",
        [typeof(double)] = """{"type":"number","format":"double"}""",
        [typeof(JsonElement)] = "true",
        [typeof(object)] = "true",
    };

    private readonly NullabilityInfoContext _nullability = new();
    private readonly SortedDictionary<string, (Type Type, JsonObject Schema)> _definitions = new(StringComparer.Ordinal);

    public JsonObject Definitions =>
        new(_definitions.Select(definition => KeyValuePair.Create(definition.Key, (JsonNode?)definition.Value.Schema)));

    public JsonObject Reference(Type type) => Define(type, () => type switch
    {
        { IsEnum: true } => EnumSchema(type),
        _ when type == typeof(CanonicalDevice) => UnionSchema(
            type, "type", NativeJson.DeviceRecords.OrderBy(record => record.Key).Select(record => (record.Key.ToString(), record.Value))),
        _ when Info(type).PolymorphismOptions is { } union => UnionSchema(
            type, union.TypeDiscriminatorPropertyName, union.DerivedTypes.Select(derived => ((string)derived.TypeDiscriminator!, derived.DerivedType))),
        _ => RecordSchema(type),
    });

    private static JsonTypeInfo Info(Type type) => NativeJson.Options.GetTypeInfo(type);

    private JsonObject Define(Type type, Func<JsonObject> build)
    {
        if (!_definitions.TryGetValue(type.Name, out var known))
        {
            _definitions.Add(type.Name, (type, []));
            _definitions[type.Name] = (type, build());
        }
        else if (known.Type != type)
        {
            throw new InvalidOperationException($"{known.Type} and {type} share the name {type.Name}. Every record of the contract needs a name of its own.");
        }

        return new JsonObject { ["$ref"] = $"#/$defs/{type.Name}" };
    }

    private JsonObject EnumSchema(Type type)
    {
        var names = Enum.GetValues(type).Cast<object>()
            .Select(value => (Name: JsonSerializer.SerializeToNode(value, Info(type))!.GetValue<string>(), Field: type.GetField(value.ToString()!)!))
            .ToList();
        var descriptions = names
            .Select(name => KeyValuePair.Create(name.Name, (JsonNode?)documentation.OfField(name.Field)))
            .Where(description => description.Value is not null)
            .ToList();
        var schema = Described(new JsonObject { ["type"] = "string" }, documentation.OfType(type));
        schema["enum"] = new JsonArray([.. names.Select(name => (JsonNode)name.Name)]);
        if (descriptions.Count > 0)
        {
            schema["x-enumDescriptions"] = new JsonObject(descriptions);
        }

        return schema;
    }

    private JsonObject UnionSchema(Type type, string discriminator, IEnumerable<(string Value, Type Record)> records)
    {
        var members = records
            .Select(member => (member.Value, Reference: Define(member.Record, () => RecordSchema(member.Record, discriminator, member.Value))))
            .ToList();
        var schema = Described([], documentation.OfType(type));
        schema["oneOf"] = new JsonArray([.. members.Select(member => member.Reference)]);
        schema["discriminator"] = new JsonObject
        {
            ["propertyName"] = discriminator,
            ["mapping"] = new JsonObject(members.Select(member => KeyValuePair.Create(member.Value, member.Reference["$ref"]?.DeepClone()))),
        };
        return schema;
    }

    private JsonObject RecordSchema(Type type, string? discriminator = null, string? discriminatorValue = null)
    {
        var info = Info(type);
        var defaults = new Lazy<object>(() => NewWithDefaults(info));
        var members = info.Properties.Where(property => property.Get is not null && property.Name != discriminator).ToList();
        var properties = new JsonObject();
        if (discriminator is not null)
        {
            properties[discriminator] = new JsonObject { ["const"] = discriminatorValue };
        }

        foreach (var property in members)
        {
            properties[property.Name] = PropertySchema(type, property, defaults);
        }

        var required = members.Where(property => property.IsRequired).Select(property => property.Name);
        if (discriminator is not null)
        {
            required = required.Prepend(discriminator);
        }

        var schema = Described(new JsonObject { ["type"] = "object" }, documentation.OfType(type));
        schema["properties"] = properties;
        if (required.Any())
        {
            schema["required"] = new JsonArray([.. required.Select(name => JsonValue.Create(name))]);
        }

        return schema;
    }

    private JsonNode PropertySchema(Type type, JsonPropertyInfo property, Lazy<object> defaults)
    {
        var member = (PropertyInfo)property.AttributeProvider!;
        var schema = Schema(property.PropertyType, _nullability.Create(member));
        var description = documentation.OfProperty(type, member);
        var hasDefault = !property.IsRequired && !property.IsGetNullable;
        if (description is null && !hasDefault)
        {
            return schema;
        }

        var described = Described(schema as JsonObject ?? [], description);
        if (hasDefault)
        {
            described["default"] = JsonSerializer.SerializeToNode(property.Get!(defaults.Value), Info(property.PropertyType));
        }

        return described;
    }

    private JsonNode Schema(Type type, NullabilityInfo nullability)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (Scalars.TryGetValue(type, out var scalar))
        {
            return JsonNode.Parse(scalar)!;
        }

        if (type.IsEnum || type == typeof(CanonicalDevice))
        {
            return Reference(type);
        }

        var info = Info(type);
        return info.Kind switch
        {
            JsonTypeInfoKind.Object => Reference(type),
            JsonTypeInfoKind.Enumerable => new JsonObject { ["type"] = "array", ["items"] = ElementSchema(info, nullability) },
            JsonTypeInfoKind.Dictionary => DictionarySchema(info, nullability),
            _ => throw new NotSupportedException($"{type} is written by a converter of its own, which the generator does not know."),
        };
    }

    private JsonObject DictionarySchema(JsonTypeInfo info, NullabilityInfo nullability)
    {
        var schema = new JsonObject { ["type"] = "object" };
        if (info.KeyType != typeof(string))
        {
            schema["propertyNames"] = Schema(info.KeyType!, nullability.GenericTypeArguments[0]);
        }

        schema["additionalProperties"] = ElementSchema(info, nullability);
        return schema;
    }

    private JsonNode ElementSchema(JsonTypeInfo info, NullabilityInfo nullability)
    {
        var element = nullability.GenericTypeArguments[^1];
        var schema = Schema(info.ElementType!, element);
        return element.ReadState is NullabilityState.Nullable && schema is JsonObject
            ? new JsonObject { ["anyOf"] = new JsonArray(schema, new JsonObject { ["type"] = "null" }) }
            : schema;
    }

    private static object NewWithDefaults(JsonTypeInfo info)
    {
        var constructor = (ConstructorInfo)info.ConstructorAttributeProvider!;
        return constructor.Invoke([.. constructor.GetParameters().Select(parameter => parameter.HasDefaultValue ? parameter.DefaultValue : null)]);
    }

    private static JsonObject Described(JsonObject schema, string? description)
    {
        if (description is not null)
        {
            schema["description"] = description;
        }

        return schema;
    }
}
