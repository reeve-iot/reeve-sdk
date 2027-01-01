# Reeve SDK

The plugin SDK of [Reeve](https://reeve-iot.dev), a self-hosted home-automation platform. It holds everything a plugin
author compiles against or runs while building a plugin, and nothing of the host: the plugin ABI, the wire protocols
between a plugin's sidecar and the host, the packaging contract, the `reeve-plugindev` tool, the plugin template, the
Node.js workload client and the testing helpers. The platform is in [reeve-iot/reeve](https://github.com/reeve-iot/reeve),
and it takes the SDK as NuGet packages like any plugin does.

## Packages

| Package | What it is |
|---|---|
| [`Reeve.PluginAbstractions`](src/Reeve.PluginAbstractions) | The plugin ABI: the interfaces, attributes and base types a plugin is built on |
| [`Reeve.Contracts`](src/Reeve.Contracts) | The canonical device model, device events and the records the plugin facades take and return |
| [`Reeve.PluginAuthoring`](src/Reeve.PluginAuthoring) | Authoring helpers: canonical value maps, unit converters and typed device builders |
| [`Reeve.Adapters.Protocol`](src/Reeve.Adapters.Protocol) | The wire protocol between an adapter sidecar and the host's workload gateway |
| [`Reeve.Adapters.Protocol.MockGateway`](src/Reeve.Adapters.Protocol.MockGateway) | A test double of the host's gateway for plugin test projects |
| [`Reeve.Discovery.Contracts`](src/Reeve.Discovery.Contracts) | The protocol between discovery sidecars and the host |
| [`Reeve.PluginAuthoring.TestKit`](src/Reeve.PluginAuthoring.TestKit) | An in-process harness and recording fakes for plugin unit tests |
| [`Reeve.PluginDev`](src/Reeve.PluginDev) | The `reeve-plugindev` dotnet tool: `pack`, `declare`, `validate`, `test`, `watch`, `deploy`, `observe replay` |
| [`Reeve.PluginTemplate`](templates/Reeve.PluginTemplate) | The `dotnet new reeve-plugin` template of a plugin project |

Four more packages are for the host and the tool, not for plugins:

| Package | Used by |
|---|---|
| [`Reeve.PluginPackaging`](src/Reeve.PluginPackaging) | The host and the tool: the files of a build, the build digest, signature payload and manifest checks |
| [`Reeve.PluginDeployment`](src/Reeve.PluginDeployment) | The host and the tool: parsing, validation and rendering of a plugin's sidecar deployment (depends on `Reeve.Workloads`) |
| [`Reeve.PluginObservation`](src/Reeve.PluginObservation) | The host and the tool: observation capture and replay |
| [`Reeve.PluginNative`](src/Reeve.PluginNative) | The host and the tool: the operations of a native plugin and their JSON records |

On npm there are `@reeve-iot/workload-client`, the Node.js client in [`node/`](node), and `@reeve-iot/widget-sdk` in
[`node/widget-sdk/`](node/widget-sdk/README.md), the types of the custom widget API and a mock of it for tests. The
packages, the tool, the template and the npm packages share one version, set in [`Directory.Build.props`](Directory.Build.props).

Plugins can also be written in Python: [`languages/python`](languages/python/README.md) has the packages and the guide.
[`native/`](native/README.md) is the interface below them, for C, C++, Rust and other compiled languages.

## Install

```bash
dotnet add package Reeve.PluginAbstractions --version <version>
dotnet add package Reeve.PluginAuthoring.TestKit --version <version>
dotnet tool install Reeve.PluginDev --version <version>
dotnet new install Reeve.PluginTemplate::<version>
npm install @reeve-iot/workload-client@<version>
npm install --save-dev @reeve-iot/widget-sdk@<version>
```

## Repository layout

| Path | Contains |
|---|---|
| `src/` | The packages above and the libraries behind the tool |
| `tests/` | Unit tests, the plugin fixtures they build and the helpers they share |
| `samples/` | `HelloWorldPlugin`, the plugins in C and C++, `native-c` and `native-cpp`, and the sample plugins the TestKit tests load |
| `templates/` | The `dotnet new` plugin template |
| `native/` | The C header, the operations and the link library of native plugins, with a guide for their authors |
| `languages/` | The packages for native plugins in Rust and in Python, each with an example |
| `node/` | `@reeve-iot/workload-client`, a TypeScript port of the adapter session client |
| `node/widget-sdk/` | `@reeve-iot/widget-sdk`, the types and the test mock of the custom widget API |
| `analyzers/` | The analyzer configuration of the published libraries and the analyzer that refuses comments |
| `schemas/` | JSON schemas of the sidecar deployment section and the Reeve extension |
| `docs/` | The tool and TestKit references and the architecture constraints |

## Build and test

You need the .NET 11 SDK.

```bash
dotnet build Reeve.Sdk.slnx -c Release
dotnet pack Reeve.Sdk.slnx -c Release -o artifacts/nupkg --no-build
dotnet test tests/Reeve.PluginPackaging.Tests -c Release --no-build
```

[CONTRIBUTING.md](CONTRIBUTING.md) lists every test project and how a release is made.

## Documentation

- [docs/README.md](docs/README.md) indexes the references kept here.
- [docs/architecture/constraints.md](docs/architecture/constraints.md) lists the rules the SDK keeps for plugin
  compatibility.
- The authoring guide, the plugin architecture and the host's rules are in the
  [platform documentation](https://github.com/reeve-iot/reeve/tree/main/docs).

## Licence

MIT, see [LICENSE](LICENSE).
