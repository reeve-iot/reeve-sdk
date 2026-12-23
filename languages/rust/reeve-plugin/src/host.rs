use std::fmt;
use std::marker::PhantomData;
use std::time::Duration;

use serde::Serialize;
use serde::de::DeserializeOwned;

use crate::text::{borrowed, c_text, taken};
use crate::{Error, Result, json, sys};

/// How important a log line is.
#[derive(Clone, Copy, Debug, PartialEq, Eq, PartialOrd, Ord)]
#[non_exhaustive]
#[repr(i32)]
pub enum Level {
    /// Every detail.
    Trace = 0,
    /// Help for finding a fault.
    Debug = 1,
    /// What the plugin does.
    Info = 2,
    /// Something unexpected the plugin can live with.
    Warning = 3,
    /// Something that failed.
    Error = 4,
    /// The plugin cannot go on.
    Critical = 5,
}

#[cfg(feature = "harness")]
impl Level {
    pub(crate) fn from_number(number: i32) -> Option<Self> {
        let levels = [
            Self::Trace,
            Self::Debug,
            Self::Info,
            Self::Warning,
            Self::Error,
            Self::Critical,
        ];
        levels.into_iter().find(|level| *level as i32 == number)
    }
}

/// The way to the host during one call: a run of a block, a step of a flow, a command to a device.
///
/// It belongs to that call: when the host gives the call up, [`is_cancelled`](Self::is_cancelled) says so and what the
/// plugin asks through it is cancelled too. The lifetime keeps it from being used after the call. What goes on longer uses
/// the [`Host`] of the instance.
///
/// ```compile_fail
/// # use reeve_plugin::{PluginType};
/// fn keep_too_long(plugin: PluginType<()>) -> PluginType<()> {
///     plugin.config_flow_ended(|host, _request| {
///         let host = host.clone();
///         std::thread::spawn(move || host.info("the call is over"));
///         Ok(())
///     })
/// }
/// ```
#[derive(Clone, PartialEq, Eq)]
pub struct CallHost<'a>(*mut sys::reeve_host, PhantomData<&'a ()>);

/// The way to the host for an instance, which [`Plugin::create`](crate::Plugin::create) gets.
///
/// It can be cloned, kept and used from any thread until the instance is dropped. A later use fails with an error.
pub type Host = CallHost<'static>;

unsafe impl Send for CallHost<'_> {}
unsafe impl Sync for CallHost<'_> {}

impl CallHost<'_> {
    pub(crate) fn new(raw: *mut sys::reeve_host) -> Self {
        Self(raw, PhantomData)
    }

    /// The pointer that the functions in [`sys`](crate::sys) take. It is valid as long as this host is.
    pub fn raw(&self) -> *mut sys::reeve_host {
        self.0
    }

    /// Asks the host for an operation by its name. The typed methods do the same; this one also reaches operations that
    /// are newer than the crate.
    pub fn call<Q, R>(&self, operation: &str, request: &Q) -> Result<R>
    where
        Q: Serialize + ?Sized,
        R: DeserializeOwned,
    {
        let response = self.call_json(operation, &json::write_request(operation, request)?)?;
        json::response(operation, &response)
    }

    /// Asks the host for an operation, with the request and the response as JSON text.
    pub fn call_json(&self, operation: &str, request: &str) -> Result<String> {
        let (name, request) = (c_text(operation), c_text(request));
        let mut response = std::ptr::null_mut();
        let status = unsafe { sys::reeve_call(self.0, name.as_ptr(), request.as_ptr(), &mut response) };
        if status == sys::REEVE_OK {
            Ok(unsafe { taken(response) })
        } else {
            Err(last_error())
        }
    }

    /// Whether the work is given up. For the host of a call this means that the host gave up this one call, for the
    /// [`Host`] of an instance that the instance is being stopped or has ended.
    pub fn is_cancelled(&self) -> bool {
        self.wait_cancelled(Duration::ZERO)
    }

    /// Waits up to `time` and returns `true` as soon as the work is given up. This is the pause of a loop that ends in
    /// time.
    ///
    /// ```no_run
    /// # fn work(host: &reeve_plugin::Host) {
    /// use std::time::Duration;
    ///
    /// while !host.wait_cancelled(Duration::from_secs(10)) {
    ///     host.debug("still here");
    /// }
    /// # }
    /// ```
    pub fn wait_cancelled(&self, time: Duration) -> bool {
        let milliseconds = i32::try_from(time.as_millis()).unwrap_or(i32::MAX);
        unsafe { sys::reeve_cancelled(self.0, milliseconds) != sys::REEVE_OK }
    }

    /// Writes a line to the log of the plugin.
    pub fn log(&self, level: Level, message: impl AsRef<str>) {
        let message = c_text(message.as_ref());
        unsafe { sys::reeve_log(self.0, level as i32, message.as_ptr()) }
    }

    /// Logs with [`Level::Debug`].
    pub fn debug(&self, message: impl AsRef<str>) {
        self.log(Level::Debug, message);
    }

    /// Logs with [`Level::Info`].
    pub fn info(&self, message: impl AsRef<str>) {
        self.log(Level::Info, message);
    }

    /// Logs with [`Level::Warning`].
    pub fn warning(&self, message: impl AsRef<str>) {
        self.log(Level::Warning, message);
    }

    /// Logs with [`Level::Error`].
    pub fn error(&self, message: impl AsRef<str>) {
        self.log(Level::Error, message);
    }
}

impl fmt::Debug for CallHost<'_> {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.write_str("Host")
    }
}

/// The version of the SDK of the host that runs the plugin.
pub fn sdk_version() -> String {
    unsafe { borrowed(sys::reeve_sdk_version()) }.into_owned()
}

pub(crate) fn last_error() -> Error {
    let mut error = std::ptr::null_mut();
    unsafe { sys::reeve_last_error(&mut error) };
    json::error(&unsafe { taken(error) })
}
