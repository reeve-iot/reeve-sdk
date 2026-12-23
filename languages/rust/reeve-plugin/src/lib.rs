//! Write plugins for [Reeve](https://github.com/reeve-iot/reeve) in Rust.
//!
//! A plugin is a program. Its `main` describes the plugin type with [`plugin`] and runs it; its instances implement
//! [`Plugin`]. What the plugin can do is what it registers.
//!
//! ```no_run
//! use std::process::ExitCode;
//! use std::sync::Arc;
//! use std::time::Duration;
//!
//! use reeve_plugin::{Host, Plugin, Result, plugin};
//! use serde::Deserialize;
//!
//! #[derive(Deserialize)]
//! struct Config {
//!     address: String,
//! }
//!
//! struct Lamp {
//!     host: Host,
//!     config: Config,
//! }
//!
//! impl Plugin for Lamp {
//!     type Config = Config;
//!
//!     fn create(host: Host, config: Config) -> Result<Self> {
//!         Ok(Self { host, config })
//!     }
//!
//!     fn start(self: &Arc<Self>) -> Result<()> {
//!         let lamp = self.clone();
//!         std::thread::spawn(move || {
//!             while !lamp.host.wait_cancelled(Duration::from_secs(10)) {
//!                 lamp.host.debug(format!("looking at {}", lamp.config.address));
//!             }
//!         });
//!         Ok(())
//!     }
//! }
//!
//! fn main() -> ExitCode {
//!     plugin::<Lamp>("lamp").run()
//! }
//! ```
//!
//! # Threads and failures
//!
//! Every call from the host comes on a thread of its own and may block. An [`Error`] or a panic fails that one call.
//! Because of this the plugin must be built with `panic = "unwind"`, which is the default.
//!
//! # Features
//!
//! - `async`: futures over the calls to the host. They need no particular executor.
//! - `harness`: the host's side for tests, in the module `harness`.

#[cfg(panic = "abort")]
compile_error!("a Reeve plugin needs panic = \"unwind\": a panic fails one call, not the whole plugin");

mod config;
mod error;
#[cfg(feature = "async")]
mod future;
#[cfg(feature = "harness")]
pub mod harness;
mod host;
mod json;
mod plugin;
mod reply;
pub mod sys;
mod text;

pub use error::{Error, Result};
pub use host::{Host, Level, sdk_version};
pub use plugin::{Plugin, PluginType, plugin};
