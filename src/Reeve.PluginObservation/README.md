# Reeve.PluginObservation

Reeve.PluginObservation holds the observation capture and replay types that the Reeve host and the `reeve-plugindev observe replay` command share.

Install it from NuGet:

```
dotnet add package Reeve.PluginObservation
```

The Reeve host and the `reeve-plugindev` tool use it. Plugins do not reference it.

The package is AOT-compatible. `ObservationReplay.RunAsync` loads the plugin assembly from disk and constructs its factory by reflection, so it is marked `RequiresUnreferencedCode` and `RequiresDynamicCode` and runs only where the JIT is available.

Documentation: https://github.com/reeve-iot/reeve/tree/main/docs

Source and issues: https://github.com/reeve-iot/reeve-sdk

Licensed under the MIT license.
