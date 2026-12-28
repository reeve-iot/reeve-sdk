# Reeve.PluginDev

Reeve.PluginDev is the Reeve plugin development tool. It watches a plugin project and reloads it on a running host, validates a manifest and assembly the way the host does, and packs and signs a release. It packs plugins that are .NET assemblies and native plugins, which are Linux programs in Rust, C or another compiled language.

Install it as a dotnet tool:

```
dotnet tool install --global Reeve.PluginDev
```

The command is `reeve-plugindev`. It needs the .NET 11 runtime and the ASP.NET Core 11 runtime.

Documentation: https://github.com/reeve-iot/reeve-sdk/tree/main/docs

Source and issues: https://github.com/reeve-iot/reeve-sdk

Licensed under the MIT license.
