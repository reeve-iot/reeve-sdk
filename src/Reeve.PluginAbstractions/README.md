# Reeve.PluginAbstractions

Reeve.PluginAbstractions is the plugin authoring SDK for Reeve: the interfaces, attributes and base types a plugin is built on.

Install it from NuGet:

```
dotnet add package Reeve.PluginAbstractions
```

Reference it from a plugin project and implement the plugin interfaces the host loads.

A plugin instance has a process of its own. Blocks, triggers, flows and alert subscribers may run in several processes of a pool at once, so they keep no shared state in statics; the rule and the advice for a plugin that needs one process are in [Processes of a plugin](https://github.com/reeve-iot/reeve-sdk/blob/main/docs/plugin-processes.md).

Documentation: https://github.com/reeve-iot/reeve/tree/main/docs

Source and issues: https://github.com/reeve-iot/reeve-sdk

Licensed under the MIT license.
