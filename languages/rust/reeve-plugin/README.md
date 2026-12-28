# reeve-plugin

Write plugins for [Reeve](https://github.com/reeve-iot/reeve), the self-hosted smart home, in Rust.

A plugin is a program that Reeve starts next to its .NET plugins. It is installed, signed, granted and updated like them.
The crate wraps the C interface of the host (`native/include/reeve.h`) so that a plugin needs no `unsafe`.

## A complete plugin

This one switches a lamp that has an HTTP interface, and adds a block to workflows. The folder
[`example`](https://github.com/reeve-iot/reeve-sdk/tree/main/languages/rust/example) has it with its tests.

```rust,no_run
use std::process::ExitCode;
use std::sync::Arc;
use std::time::Duration;

use reeve_plugin::records::*;
use reeve_plugin::{Error, Host, HttpOptions, Plugin, PluginType, Result, codes, plugin, ureq};
use serde::{Deserialize, Serialize};

#[derive(Deserialize)]
struct Config {
    address: String,
}

struct Lamp {
    host: Host,
    config: Config,
    http: ureq::Agent,
}

impl Plugin for Lamp {
    type Config = Config;

    fn create(host: Host, config: Config) -> Result<Self> {
        let http = host.http(&HttpOptions::new().timeout(Duration::from_secs(10)))?;
        Ok(Self { host, config, http })
    }

    fn start(self: &Arc<Self>) -> Result<()> {
        self.describe()?;
        let lamp = self.clone();
        std::thread::spawn(move || {
            while !lamp.host.wait_cancelled(Duration::from_secs(10)) {
                if let Err(error) = lamp.report() {
                    lamp.host.warning(format!("The lamp does not answer: {error}"));
                }
            }
        });
        Ok(())
    }
}

impl Lamp {
    fn url(&self) -> String {
        format!("http://{}/power", self.config.address)
    }

    fn describe(&self) -> Result<()> {
        let power = DiscoveredSwitchChannel::new(0, "Power", "power", true);
        let device = DiscoveredSwitchDevice::new([power], "lamp", "Lamp");
        self.host.device_discovered(&DeviceDiscoveredRequest::new(device))?;
        self.report()
    }

    fn report(&self) -> Result<()> {
        let power = self.http.get(self.url()).call()?.body_mut().read_to_string()?;
        let state = SwitchDevice::new([SwitchChannel::new(0, power == "on")], "lamp", "Lamp", true);
        self.host.device_state(&DeviceStateRequest::new("lamp").with_state(state))
    }

    fn command(&self, command: &DeviceCommand) -> Result<()> {
        let on = match &command.values[..] {
            [value] if value.key == "switch.channels[0].isOn" => value.bool_value,
            _ => None,
        };
        let Some(on) = on else {
            return Err(Error::coded(codes::NOT_SUPPORTED, "The lamp can only be switched."));
        };
        self.http.put(self.url()).send(if on { "on" } else { "off" })?;
        self.report()
    }
}

#[derive(Deserialize)]
#[serde(rename_all = "PascalCase")]
struct Color {
    mired: f64,
}

#[derive(Serialize)]
#[serde(rename_all = "PascalCase")]
struct Temperature {
    kelvin: f64,
}

fn lamp() -> PluginType<Lamp> {
    plugin::<Lamp>("lamp")
        .input_command(|lamp, _, request| lamp.command(&request.command))
        .input_resync(|lamp, _| lamp.describe())
        .block("lamp.kelvin", |_, color: Color| {
            Ok(Temperature {
                kelvin: 1_000_000.0 / color.mired,
            })
        })
}

fn main() -> ExitCode {
    lamp().run()
}
```

What a plugin registers is what the host knows it can do. Every operation of the host is a method of the host in the crate, and every
operation of the plugin a method of `PluginType`, with typed records in `reeve_plugin::records`. A handler gets the `Arc` of
its instance, so a thread that it starts can keep a clone. A device command, a run of a block or another call gets a host of
its own that ends with the call; `is_cancelled` says whether its caller gave up.

An error or a panic fails one call, never the plugin. The message is for people, so leave secrets out of it. The records
show `***` for theirs when they are printed.

## Set up

```toml
[dependencies]
reeve-plugin = { version = "1.14", features = ["http"] }
serde = { version = "1", features = ["derive"] }

[dev-dependencies]
reeve-plugin = { version = "1.14", features = ["harness"] }
```

Plugins run on Linux with glibc, on x64 and arm64. Building one takes a C compiler for the target, which Rust needs for
linking anyway: the crate builds a stub of the host's library with it. The real library is on the host.

For the other architecture name its compiler twice, once for the crate and once for Cargo:

```bash
export CC_aarch64_unknown_linux_gnu=aarch64-linux-gnu-gcc
export CARGO_TARGET_AARCH64_UNKNOWN_LINUX_GNU_LINKER=aarch64-linux-gnu-gcc
cargo build --release --target aarch64-unknown-linux-gnu
```

## Pack

The manifest `reeve-plugin.json` names the program and declares what the plugin offers; the example has
[one](https://github.com/reeve-iot/reeve-sdk/blob/main/languages/rust/example/reeve-plugin.json). Put the program for each
platform into a directory of its own and pack them with
[`reeve-plugindev`](https://github.com/reeve-iot/reeve-sdk/blob/main/docs/plugin-dev-cli.md#pack-for-a-native-plugin).
Run `cargo build --release` last, right before you pack: `cargo test --release` and `--all-targets` build the harness into
the same program, which then does not run on the host.

```bash
reeve-plugindev pack --build linux-x64=build/x64 --build linux-arm64=build/arm64 --unsigned
reeve-plugindev sign --key key.pem --signed-by me
```

In a release workflow, run `sign` in [a job of its own](https://github.com/reeve-iot/reeve-sdk/blob/main/docs/plugin-dev-cli.md#a-release-in-two-jobs), so that no build step can reach the key.

