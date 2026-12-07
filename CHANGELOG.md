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
- The plugin template references the 1.4.0 SDK packages: `Reeve.PluginAbstractions`, `Reeve.PluginAuthoring.TestKit`
  and the `reeve.plugindev` tool. The template is versioned with the SDK, and each release sets these pins to its
  own version.
