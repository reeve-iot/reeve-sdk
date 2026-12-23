# Reeve.PluginPackaging

Reeve.PluginPackaging is the plugin packaging contract: the files of a build and its digest, the signature payload and the manifest and assembly checks that the Reeve host and the `reeve-plugindev` tool apply to a plugin build. A build is a .NET assembly for a target framework or a native program for a runtime identifier (`linux-x64`, `linux-arm64`).

Install it from NuGet:

```
dotnet add package Reeve.PluginPackaging
```

The Reeve host and the `reeve-plugindev` tool use it. Plugins do not reference it.

Documentation: https://github.com/reeve-iot/reeve/tree/main/docs

Source and issues: https://github.com/reeve-iot/reeve-sdk

Licensed under the MIT license.
