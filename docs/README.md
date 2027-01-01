# Documentation

| Page | What it covers |
|---|---|
| [plugin-dev-cli.md](plugin-dev-cli.md) | `reeve-plugindev`: install, every subcommand, exit codes and the checks it runs |
| [plugin-testkit.md](plugin-testkit.md) | `Reeve.PluginAuthoring.TestKit`: the harness, the fakes and a typical test |
| [plugin-processes.md](plugin-processes.md) | Which plugin code runs in one pool process and which may run in several, and what that asks of a plugin |
| [../native/README.md](../native/README.md) | Native plugins in C, C++, Rust and other compiled languages: the C interface, its rules and every operation |
| [../languages/python/README.md](../languages/python/README.md) | Plugins in Python: from an empty directory to a package, devices that are polled, flows, blocks and tests |
| [../node/widget-sdk/README.md](../node/widget-sdk/README.md) | Custom widgets: the types of `window.reeve` and the mock for a widget's tests |
| [architecture/constraints.md](architecture/constraints.md) | The reference set, the append-only contract rules, releases and what the build enforces |

The plugin authoring guide, the plugin architecture and what the host enforces are in the
[platform documentation](https://github.com/reeve-iot/reeve/tree/main/docs).
Package READMEs sit beside each project under `src/`.
