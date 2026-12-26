//! The host's side for tests. It drives a plugin in the test process, without a pool.
//!
//! Enable the feature `harness` for the tests of a plugin and leave it off for the plugin itself:
//!
//! ```toml
//! [dev-dependencies]
//! reeve-plugin = { version = "1.14", features = ["harness"] }
//! ```
//!
//! The harness calls the plugin through the same C interface as the real library: on threads of its own, with JSON,
//! with panics caught. [`Harness::answer`] decides what the host says, [`Harness::asked`] and
//! [`Harness::wait_asked`] read what the plugin asked for:
//!
//! ```
//! use std::sync::Arc;
//!
//! use reeve_plugin::harness::Harness;
//! use reeve_plugin::records::*;
//! use reeve_plugin::{Host, Plugin, Result, plugin};
//!
//! struct Lamp(Host);
//!
//! impl Plugin for Lamp {
//!     type Config = serde_json::Value;
//!
//!     fn create(host: Host, _: Self::Config) -> Result<Self> {
//!         Ok(Self(host))
//!     }
//!
//!     fn start(self: &Arc<Self>) -> Result<()> {
//!         let lamp = DiscoveredSwitchDevice::new([], "lamp", "Lamp");
//!         self.0.device_discovered(&DeviceDiscoveredRequest::new(lamp))
//!     }
//! }
//!
//! let harness = Harness::new(plugin::<Lamp>("lamp"));
//! let instance = harness.create(serde_json::json!({}));
//! instance.start()?;
//! assert_eq!(harness.asked::<DeviceDiscoveredRequest>("device.discovered").len(), 1);
//! # Ok::<(), reeve_plugin::Error>(())
//! ```
//!
//! The harness refuses what the host refuses: operations it does not know, a part of a group that belongs together, a call
//! that does not go with the kind of its host. It knows the operations of this version of the crate.
//!
//! A plugin in C runs in it too: build its sources into the test with `-Dmain=plugin_main` and start it with
//! [`Harness::main`]. A plugin in C++ also needs a function with a C name that calls `plugin_main`; the
//! [sample in C++](https://github.com/reeve-iot/reeve-sdk/tree/main/samples/native-cpp#test) shows such a test.

mod calls;
mod exports;
mod handles;
mod network;
mod rules;
mod scopes;

use std::collections::HashMap;
use std::ffi::{CStr, c_char, c_void};
use std::fmt;
use std::marker::PhantomData;
use std::sync::mpsc::{Receiver, Sender, channel};
use std::sync::{Arc, Condvar, Mutex, MutexGuard, PoisonError, Weak};
use std::thread::{self, JoinHandle};
use std::time::Duration;

use serde::Serialize;
use serde::de::DeserializeOwned;
use serde_json::Value;

use crate::reply::guarded;
use crate::text::{borrowed, c_text};
use crate::{Error, Level, Plugin, PluginType, Result, codes, json, sys};
use calls::Calls;
use exports::{STAGE, Stage};
use handles::{HostHandle, open_reply};

const PATIENCE: Duration = Duration::from_secs(10);

type Answer = Arc<dyn Fn(Value) -> Result<Value> + Send + Sync>;

fn locked<T>(mutex: &Mutex<T>) -> MutexGuard<'_, T> {
    mutex.lock().unwrap_or_else(PoisonError::into_inner)
}

fn optional<'a>(name: &str, text: *const c_char) -> Result<Option<&'a str>> {
    if text.is_null() {
        return Ok(None);
    }
    let text = unsafe { CStr::from_ptr(text) }.to_str();
    let text = text.map_err(|_| Error::coded(codes::INVALID_ARGUMENT, format!("{name} is not UTF-8.")))?;
    Ok(Some(text))
}

fn required<'a>(name: &str, text: *const c_char) -> Result<&'a str> {
    optional(name, text)?.ok_or_else(|| Error::coded(codes::INVALID_ARGUMENT, format!("{name} is NULL.")))
}

fn read_text<T: DeserializeOwned>(name: &str, text: &str) -> Result<T> {
    serde_json::from_str(text)
        .map_err(|error| Error::coded(codes::INVALID_JSON, format!("{name} cannot be read: {error}")))
}

#[derive(Default)]
struct State {
    answers: Mutex<HashMap<String, Answer>>,
    asked: Mutex<Vec<(String, Value)>>,
    asked_more: Condvar,
    log: Mutex<Vec<(Level, String)>>,
}

impl State {
    fn ask(&self, operation: &str, request: &str) -> Result<String> {
        let request: Value = read_text("request_json", request)?;
        let answer = locked(&self.answers).get(operation).cloned();
        locked(&self.asked).push((operation.to_owned(), request.clone()));
        self.asked_more.notify_all();
        match answer {
            Some(answer) => guarded("the answer of the test", || {
                json::write_response(operation, &answer(request)?)
            }),
            None => Ok(String::from("{}")),
        }
    }

    fn log(&self, level: Level, message: &str) {
        locked(&self.log).push((level, message.to_owned()));
    }

    fn log_once(&self, level: Level, message: &str) {
        let mut log = locked(&self.log);
        if !log.iter().any(|(_, line)| line == message) {
            log.push((level, message.to_owned()));
        }
    }
}

#[derive(Clone, Copy)]
struct Table(sys::reeve_plugin);
unsafe impl Send for Table {}

#[derive(Clone, Copy)]
struct Pointer(*mut c_void);
unsafe impl Send for Pointer {}

/// A plugin under test, with a host whose answers the test decides.
///
/// Dropping it gives up the calls that still run and waits for them. The drop panics when one of them does not return
/// within ten seconds.
pub struct Harness {
    state: Arc<State>,
    calls: Arc<Calls>,
    table: Table,
    close: Option<Sender<()>>,
    main: Option<JoinHandle<()>>,
}

impl Harness {
    /// Starts a plugin written with this crate.
    ///
    /// # Panics
    ///
    /// When the host would refuse the plugin.
    pub fn new<P: Plugin>(plugin: PluginType<P>) -> Self {
        Self::main(move || {
            let _ = plugin.run();
        })
    }

    /// Starts a plugin by its main function, which calls `reeve_run`. This is the way for a plugin in C.
    ///
    /// # Panics
    ///
    /// When the host would refuse the plugin, or when `reeve_run` is not called within ten seconds.
    pub fn main(main: impl FnOnce() + Send + 'static) -> Self {
        let (opened, table) = channel();
        let (close, closed) = channel();
        let main = thread::spawn(move || {
            STAGE.set(Some(Stage { opened, closed }));
            main();
            STAGE.set(None);
        });
        let table = match table.recv_timeout(PATIENCE).expect("the plugin did not call reeve_run") {
            Ok(table) => table,
            Err(refused) => panic!("reeve_run refused the plugin: {refused}"),
        };
        Self {
            state: Arc::default(),
            calls: Arc::default(),
            table,
            close: Some(close),
            main: Some(main),
        }
    }

    /// The plugin type.
    pub fn type_id(&self) -> String {
        unsafe { borrowed(self.table.0.plugin_type_id) }.into_owned()
    }

    /// What the plugin says about itself besides its operations.
    pub fn facts(&self) -> Value {
        let facts = unsafe { borrowed(self.table.0.facts_json) };
        serde_json::from_str(if facts.is_empty() { "{}" } else { &facts }).expect("the facts are not JSON")
    }

    /// The operations the plugin registered.
    pub fn operations(&self) -> Vec<String> {
        rules::names(&self.table.0).expect("the operations are not UTF-8")
    }

    /// Decides what the host answers to an operation. Without it the answer is `{}`, which is right for reports.
    /// A panic in `answer` fails the call of the plugin and not the test.
    pub fn answer<Q: DeserializeOwned, R: Serialize>(
        &self,
        operation: &str,
        answer: impl Fn(Q) -> Result<R> + Send + Sync + 'static,
    ) {
        let name = operation.to_owned();
        let answer = move |request: Value| {
            let request = json::request(&name, &request.to_string())?;
            Ok(serde_json::to_value(answer(request)?)?)
        };
        locked(&self.state.answers).insert(operation.to_owned(), Arc::new(answer));
    }

    /// The requests the plugin has made with an operation so far, the oldest first.
    pub fn asked<Q: DeserializeOwned>(&self, operation: &str) -> Vec<Q> {
        read_all(&locked(&self.state.asked), operation)
    }

    /// Waits until the plugin has made `count` requests with an operation and returns them.
    ///
    /// # Panics
    ///
    /// When it does not happen within ten seconds.
    pub fn wait_asked<Q: DeserializeOwned>(&self, operation: &str, count: usize) -> Vec<Q> {
        let made = |asked: &Vec<(String, Value)>| asked.iter().filter(|(name, _)| name == operation).count();
        let waited = self
            .state
            .asked_more
            .wait_timeout_while(locked(&self.state.asked), PATIENCE, |asked| made(asked) < count);
        let (asked, _) = waited.unwrap_or_else(PoisonError::into_inner);
        assert!(
            made(&asked) >= count,
            "the plugin asked for '{operation}' {} times, not {count}",
            made(&asked)
        );
        read_all(&asked, operation)
    }

    /// The lines the plugin has logged.
    pub fn log(&self) -> Vec<(Level, String)> {
        locked(&self.state.log).clone()
    }

    /// Calls an operation of the plugin type and waits for the answer.
    ///
    /// # Panics
    ///
    /// When the plugin does not answer within ten seconds.
    pub fn call<Q: Serialize + ?Sized, R: DeserializeOwned>(&self, operation: &str, request: &Q) -> Result<R> {
        self.begin(operation, request).wait()
    }

    /// Calls an operation of the plugin type without waiting, to cancel it or to run several at once.
    pub fn begin<Q: Serialize + ?Sized, R: DeserializeOwned>(&self, operation: &str, request: &Q) -> Running<R> {
        self.begin_on(
            Pointer(std::ptr::null_mut()),
            HostHandle::of_call(&self.state, operation, false),
            operation,
            request,
        )
    }

    fn begin_on<Q: Serialize + ?Sized, R: DeserializeOwned>(
        &self,
        instance: Pointer,
        host: HostHandle,
        operation: &str,
        request: &Q,
    ) -> Running<R> {
        let table = self.table;
        let request = json::write_request(operation, request).expect("the request is not JSON");
        let (operation, request) = (c_text(operation), c_text(&request));
        let name = operation.to_string_lossy().into_owned();
        let host = Arc::new(host);
        let called = Pointer(host.raw().cast());
        let handle = Arc::downgrade(&host);
        let answer = self.on_thread(instance, Some(host), move |reply| {
            let (table, instance, called) = (table, instance, called);
            let call = table.0.call.expect("the plugin has no call");
            unsafe {
                call(
                    table.0.user,
                    instance.0,
                    called.0.cast(),
                    operation.as_ptr(),
                    request.as_ptr(),
                    reply,
                );
            }
        });
        Running {
            name,
            host: handle,
            answer,
            response: PhantomData,
        }
    }
}

fn read_all<Q: DeserializeOwned>(asked: &[(String, Value)], operation: &str) -> Vec<Q> {
    asked
        .iter()
        .filter(|(name, _)| name == operation)
        .map(|(_, request)| {
            json::request(operation, &request.to_string()).expect("the plugin sent another request than the test reads")
        })
        .collect()
}

fn wait_for(what: &str, answer: &Receiver<Result<String>>) -> Result<String> {
    answer
        .recv_timeout(PATIENCE)
        .unwrap_or_else(|_| panic!("the plugin did not answer '{what}'"))
}

impl Harness {
    fn on_thread(
        &self,
        instance: Pointer,
        host: Option<Arc<HostHandle>>,
        call: impl FnOnce(*mut sys::reeve_reply) + Send + 'static,
    ) -> Receiver<Result<String>> {
        let ticket = self.calls.begin(instance.0.addr(), host.as_ref());
        let (sender, answer) = channel();
        let reply = open_reply(&self.state, sender, host, ticket.clone());
        thread::spawn(move || {
            call(std::ptr::without_provenance_mut(reply));
            drop(ticket);
        });
        answer
    }

    /// Makes an instance of the plugin. Fields of the configuration that are not text are sent as JSON text, as the
    /// host does it. A plugin that refuses the configuration says so in [`Instance::start`].
    ///
    /// # Panics
    ///
    /// When a plugin in another language returns a failure or stores no instance.
    pub fn create(&self, configuration: Value) -> Instance<'_> {
        let host = HostHandle::of_instance(&self.state);
        let configuration = c_text(&as_text_fields(configuration).to_string());
        let create = self.table.0.create.expect("the plugin has no create");
        let mut instance = std::ptr::null_mut();
        let status = unsafe { create(self.table.0.user, host.raw(), configuration.as_ptr(), &mut instance) };
        assert_eq!(status, sys::REEVE_OK, "create failed");
        assert!(!instance.is_null(), "create stored no instance");
        Instance {
            harness: self,
            host,
            instance: Pointer(instance),
        }
    }
}

fn as_text_fields(configuration: Value) -> Value {
    let Value::Object(fields) = configuration else {
        return configuration;
    };
    let text = |value| match value {
        Value::String(text) => text,
        other => other.to_string(),
    };
    fields
        .into_iter()
        .filter(|(_, value)| !value.is_null())
        .map(|(name, value)| (name, text(value)))
        .collect()
}

impl fmt::Debug for Harness {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.debug_tuple("Harness").field(&self.type_id()).finish()
    }
}

impl Drop for Harness {
    fn drop(&mut self) {
        if !self.calls.give_up(None) {
            std::mem::forget(self.close.take());
            return stuck("the harness");
        }
        self.close = None;
        if let Some(main) = self.main.take() {
            let _ = main.join();
        }
    }
}

fn stuck(what: &str) {
    assert!(
        thread::panicking(),
        "a call of the plugin still ran when {what} was dropped, and it did not give up"
    );
}

/// An instance of the plugin under test.
///
/// Dropping it gives up the calls that still run, waits for them and destroys the instance. The drop panics when one of
/// them does not return within ten seconds.
pub struct Instance<'a> {
    harness: &'a Harness,
    host: HostHandle,
    instance: Pointer,
}

impl Instance<'_> {
    /// Starts the instance.
    pub fn start(&self) -> Result<()> {
        self.lifecycle("start", self.harness.table.0.start)
    }

    /// Stops the instance. The [`wait_cancelled`](crate::CallHost::wait_cancelled) of its own host returns first.
    pub fn stop(&self) -> Result<()> {
        self.host.cancel();
        self.lifecycle("stop", self.harness.table.0.stop)
    }

    /// Calls an operation of the instance and waits for the answer.
    ///
    /// # Panics
    ///
    /// When the plugin does not answer within ten seconds.
    pub fn call<Q: Serialize + ?Sized, R: DeserializeOwned>(&self, operation: &str, request: &Q) -> Result<R> {
        self.begin(operation, request).wait()
    }

    /// Calls an operation of the instance without waiting.
    pub fn begin<Q: Serialize + ?Sized, R: DeserializeOwned>(&self, operation: &str, request: &Q) -> Running<R> {
        let host = HostHandle::of_call(&self.harness.state, operation, true);
        self.harness.begin_on(self.instance, host, operation, request)
    }

    fn lifecycle(
        &self,
        what: &'static str,
        callback: Option<unsafe extern "C" fn(*mut c_void, *mut sys::reeve_reply)>,
    ) -> Result<()> {
        let callback = callback.expect("the plugin lacks a callback");
        let instance = self.instance;
        let answer = self.harness.on_thread(instance, None, move |reply| {
            let instance = instance;
            unsafe { callback(instance.0, reply) }
        });
        wait_for(what, &answer).map(|_| ())
    }
}

impl fmt::Debug for Instance<'_> {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.write_str("Instance")
    }
}

impl Drop for Instance<'_> {
    fn drop(&mut self) {
        self.host.cancel();
        if !self.harness.calls.give_up(Some(self.instance.0.addr())) {
            return stuck("its instance");
        }
        if let Some(destroy) = self.harness.table.0.destroy {
            unsafe { destroy(self.instance.0) };
        }
    }
}

/// A call the plugin is working on.
pub struct Running<R> {
    name: String,
    host: Weak<HostHandle>,
    answer: Receiver<Result<String>>,
    response: PhantomData<fn() -> R>,
}

impl<R: DeserializeOwned> Running<R> {
    /// Gives the call up, as the caller would do it. What the plugin asks through the host of the call fails from then on
    /// with [`CANCELLED`](crate::codes::CANCELLED).
    pub fn cancel(&self) {
        if let Some(host) = self.host.upgrade() {
            host.cancel();
        }
    }

    /// Waits for the answer.
    ///
    /// # Panics
    ///
    /// When the plugin does not answer within ten seconds.
    pub fn wait(self) -> Result<R> {
        json::response(&self.name, &wait_for(&self.name, &self.answer)?)
    }
}

impl<R> fmt::Debug for Running<R> {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.debug_tuple("Running").field(&self.name).finish()
    }
}
