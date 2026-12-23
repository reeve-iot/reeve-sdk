//! A lamp with an HTTP interface, and a workflow block.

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
        self.host
            .device_state(&DeviceStateRequest::new("lamp").with_state(state))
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

#[cfg(test)]
mod tests;
