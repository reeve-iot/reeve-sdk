using System.Text.Json;

namespace Reeve.PluginPackaging.Declarations;

public static class ManifestDeclarationReader
{
    public static PluginDeclarationReading Read(
        JsonElement manifest,
        string pluginTypeId)
    {
        if (!manifest.TryGetProperty(PluginDeclarationSchema.Member, out var section))
            return new PluginDeclarationReading(null, null);

        var reading = PluginDeclarations.Read(section);
        if (reading.Declaration?.Factory is not { } factory)
            return reading;

        var errors = PluginFactoryRules.ValidateDeclared(pluginTypeId, factory);
        return errors.Count == 0 ? reading : new PluginDeclarationReading(null, errors[0]);
    }
}
