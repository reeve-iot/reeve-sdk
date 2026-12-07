# Changelog

All notable changes to the Reeve SDK are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses
[Semantic Versioning](https://semver.org/spec/v2.0.0.html). Removing or renaming a public member is a major
change.

## Unreleased

### Changed

- The SDK is released from this repository, with the history of the platform paths it came from and of
  `reeve-testkit`. 1.4.0 is the first release made here. It carries `Reeve.PluginAbstractions`, `Reeve.Contracts`,
  `Reeve.PluginAuthoring`, `Reeve.Adapters.Protocol`, `Reeve.Adapters.Protocol.MockGateway`,
  `Reeve.Discovery.Contracts`, `Reeve.PluginAuthoring.TestKit` and the `Reeve.PluginDev` tool under their existing
  package ids, all at one version. The TestKit references `Reeve.PluginAbstractions` as a project.
- The assembly version of every SDK assembly is `1.0.0.0`: the major version of `<Version>` followed by zeros. A plugin
  built against one release of the SDK binds to every release of the same major version. The file version is the
  numeric core of `<Version>` and the informational version is `<Version>`.
- `ReeveWorkflow.Abstractions` is referenced as the range `[1.2.0,2.0.0)`, like the `Reeve.Workloads.*` packages.
- `ObserveHostServices`, `ObserveEffects`, `ObserveEffectException`, `ObserveRecordingConsumer`, `ObserveCheckpoints` and
  `JsonStructuralDiff` in `Reeve.PluginObservation` are internal. `ObservationReplay` and its report are the entry
  point.
- Every published library tracks its public API in `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` and runs
  package validation when it is packed. The build refuses `InternalsVisibleTo` in a project under `src/`
  (`REEVE0102`) and comments in C# source (`REEVE0103`).
- The plugin template references the 1.4.0 SDK packages: `Reeve.PluginAbstractions`, `Reeve.PluginAuthoring.TestKit`
  and the `reeve.plugindev` tool. The template is versioned with the SDK, and each release sets these pins to its
  own version.
