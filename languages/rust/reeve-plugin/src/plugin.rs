use std::collections::BTreeMap;
use std::ffi::{CStr, CString, c_char, c_int, c_void};
use std::marker::PhantomData;
use std::os::unix::ffi::OsStringExt;
use std::process::ExitCode;
use std::sync::Arc;

use serde::Serialize;
use serde::de::DeserializeOwned;

use crate::block::RunBlock;
use crate::flow::Repair;
use crate::parts::TakeAlert;
use crate::reply::{answer, guarded};
use crate::text::{borrowed, c_text};
use crate::{CallHost, Error, Host, Result, codes, config, json, sys};

/// An instance of the plugin: one entry the household set up, with its own configuration.
///
/// The host may call an instance from several threads at once, and every call may block.
pub trait Plugin: Send + Sync + Sized + 'static {
    /// The configuration of an instance. The host sends every field as text; the crate parses it into the type of the
    /// field, and lists and structures from JSON. An empty text is `None` for an [`Option`]. `()` takes no notice of
    /// the configuration.
    type Config: DeserializeOwned;

    /// Makes an instance. A failure is reported as the failure of the start. Reach for devices in
    /// [`start`](Self::start).
    fn create(host: Host, config: Self::Config) -> Result<Self>;

    /// Starts the instance. A thread that goes on running holds a clone of the [`Arc`] and ends when
    /// [`Host::wait_cancelled`] says so: the host of an instance is cancelled when the instance is stopped.
    fn start(self: &Arc<Self>) -> Result<()> {
        Ok(())
    }

    /// Stops the instance.
    fn stop(&self) -> Result<()> {
        Ok(())
    }
}

/// A plugin that has only blocks, flows or other parts of the type needs no instance of its own.
impl Plugin for () {
    type Config = serde::de::IgnoredAny;

    fn create(_host: Host, _config: Self::Config) -> Result<Self> {
        Ok(())
    }
}

pub(crate) struct Call<'a, P> {
    pub(crate) plugin: &'a PluginType<P>,
    pub(crate) instance: Option<&'a Arc<P>>,
    pub(crate) host: &'a CallHost<'a>,
    operation: &'a str,
    request: &'a str,
}

impl<P> Call<'_, P> {
    pub(crate) fn read<Q: DeserializeOwned>(&self) -> Result<Q> {
        json::request(self.operation, self.request)
    }
}

type Handler<P> = Box<dyn Fn(&Call<'_, P>) -> Result<String> + Send + Sync>;

/// A plugin type and everything it can do. [`plugin`] makes one.
///
/// What is registered here is what the host knows the plugin can do; nothing else has to be listed.
pub struct PluginType<P> {
    type_id: CString,
    handlers: BTreeMap<CString, Handler<P>>,
    facts: serde_json::Map<String, serde_json::Value>,
    pub(crate) blocks: BTreeMap<String, RunBlock>,
    pub(crate) alerts: BTreeMap<String, TakeAlert>,
    pub(crate) repairs: BTreeMap<String, Repair<P>>,
    instance: PhantomData<fn() -> P>,
}

/// Describes the plugin type `type_id`, whose instances are `P`.
pub fn plugin<P: Plugin>(type_id: &str) -> PluginType<P> {
    PluginType {
        type_id: c_text(type_id),
        handlers: BTreeMap::new(),
        facts: serde_json::Map::new(),
        blocks: BTreeMap::new(),
        alerts: BTreeMap::new(),
        repairs: BTreeMap::new(),
        instance: PhantomData,
    }
}

impl<P: Plugin> PluginType<P> {
    /// Answers an operation of an instance by its name. The typed methods do the same; this one also reaches operations
    /// that are newer than the crate.
    ///
    /// The handler gets the [`Arc`] of the instance: a thread that goes on after the call holds a clone of it.
    #[must_use]
    pub fn on_instance<Q, R>(
        self,
        operation: &str,
        handler: impl Fn(&Arc<P>, &CallHost<'_>, Q) -> Result<R> + Send + Sync + 'static,
    ) -> Self
    where
        Q: DeserializeOwned,
        R: Serialize,
    {
        self.on(operation, move |call| {
            let missing = || Error::coded(codes::INVALID_STATE, format!("'{}' needs an instance", call.operation));
            handler(call.instance.ok_or_else(missing)?, call.host, call.read()?)
        })
    }

    /// Answers an operation of the plugin type by its name.
    #[must_use]
    pub fn on_type<Q, R>(
        self,
        operation: &str,
        handler: impl Fn(&CallHost<'_>, Q) -> Result<R> + Send + Sync + 'static,
    ) -> Self
    where
        Q: DeserializeOwned,
        R: Serialize,
    {
        self.on(operation, move |call| handler(call.host, call.read()?))
    }

    pub(crate) fn on<R: Serialize>(
        mut self,
        operation: &str,
        handler: impl Fn(&Call<'_, P>) -> Result<R> + Send + Sync + 'static,
    ) -> Self {
        let handler = move |call: &Call<'_, P>| json::write_response(call.operation, &handler(call)?);
        self.handlers.insert(c_text(operation), Box::new(handler));
        self
    }

    pub(crate) fn fact(mut self, name: &str, value: serde_json::Value) -> Self {
        self.facts.insert(name.to_owned(), value);
        self
    }

    /// Runs the plugin until the host stops it. This is the whole `main` of a plugin.
    ///
    /// What the plugin registered stays in memory until the process ends, because a call that does not give up in time
    /// still uses it.
    #[must_use = "`main` returns it, so that the host learns how the plugin ended"]
    pub fn run(self) -> ExitCode {
        let plugin: &'static Self = Box::leak(Box::new(self));
        let arguments: Vec<CString> = std::env::args_os()
            .filter_map(|argument| CString::new(argument.into_vec()).ok())
            .collect();
        let mut argv: Vec<*mut c_char> = arguments.iter().map(|argument| argument.as_ptr().cast_mut()).collect();
        let argc = argv.len() as c_int;
        argv.push(std::ptr::null_mut());
        let status = plugin.with_table(|table| unsafe { sys::reeve_run(table, argc, argv.as_mut_ptr()) });
        if status == sys::REEVE_OK {
            return ExitCode::SUCCESS;
        }
        eprintln!("{}", crate::host::last_error());
        ExitCode::FAILURE
    }

    pub(crate) fn with_table<T>(&self, run: impl FnOnce(&sys::reeve_plugin) -> T) -> T {
        let mut operations: Vec<*const c_char> = self.handlers.keys().map(|name| name.as_ptr()).collect();
        operations.push(std::ptr::null());
        let facts = c_text(&serde_json::Value::Object(self.facts.clone()).to_string());
        run(&sys::reeve_plugin {
            struct_size: size_of::<sys::reeve_plugin>() as u32,
            plugin_type_id: self.type_id.as_ptr(),
            operations: operations.as_ptr(),
            facts_json: if self.facts.is_empty() {
                std::ptr::null()
            } else {
                facts.as_ptr()
            },
            user: std::ptr::from_ref(self).cast_mut().cast(),
            create: Some(create::<P>),
            start: Some(start::<P>),
            stop: Some(stop::<P>),
            destroy: Some(destroy::<P>),
            call: Some(call::<P>),
        })
    }

    fn answer(
        &self,
        instance: Option<&Arc<P>>,
        host: &CallHost<'_>,
        operation: &CStr,
        request: &str,
    ) -> Result<String> {
        let name = operation.to_string_lossy();
        let handler = self
            .handlers
            .get(operation)
            .ok_or_else(|| Error::coded(codes::OPERATION_UNKNOWN, format!("the plugin does not answer '{name}'")))?;
        handler(&Call {
            plugin: self,
            instance,
            host,
            operation: &name,
            request,
        })
    }
}

type Created<P> = Result<Arc<P>>;

unsafe extern "C" fn create<P: Plugin>(
    _user: *mut c_void,
    host: *mut sys::reeve_host,
    config_json: *const c_char,
    instance: *mut *mut c_void,
) -> i32 {
    let config_json = unsafe { borrowed(config_json) };
    let created: Created<P> = guarded("the plugin", || {
        Ok(Arc::new(P::create(Host::new(host), config::read(&config_json)?)?))
    });
    unsafe { *instance = Box::into_raw(Box::new(created)).cast() };
    sys::REEVE_OK
}

unsafe fn instance_of<P: Plugin>(instance: *mut c_void) -> Created<P> {
    unsafe { &*instance.cast::<Created<P>>() }.clone()
}

unsafe extern "C" fn start<P: Plugin>(instance: *mut c_void, reply: *mut sys::reeve_reply) {
    unsafe {
        answer(reply, || {
            instance_of::<P>(instance)?.start().map(|()| String::from("{}"))
        })
    }
}

unsafe extern "C" fn stop<P: Plugin>(instance: *mut c_void, reply: *mut sys::reeve_reply) {
    unsafe {
        answer(reply, || {
            instance_of::<P>(instance)?.stop().map(|()| String::from("{}"))
        })
    }
}

unsafe extern "C" fn destroy<P: Plugin>(instance: *mut c_void) {
    let _ = guarded("the plugin", || {
        drop(unsafe { Box::from_raw(instance.cast::<Created<P>>()) });
        Ok(())
    });
}

unsafe extern "C" fn call<P: Plugin>(
    user: *mut c_void,
    instance: *mut c_void,
    host: *mut sys::reeve_host,
    operation: *const c_char,
    request_json: *const c_char,
    reply: *mut sys::reeve_reply,
) {
    unsafe {
        answer(reply, || {
            let plugin = &*user.cast::<PluginType<P>>();
            let instance = if instance.is_null() {
                None
            } else {
                Some(instance_of::<P>(instance)?)
            };
            let operation = CStr::from_ptr(operation);
            plugin.answer(
                instance.as_ref(),
                &CallHost::new(host),
                operation,
                &borrowed(request_json),
            )
        });
    }
}
