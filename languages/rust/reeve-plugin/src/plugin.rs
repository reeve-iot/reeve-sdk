use std::collections::BTreeMap;
use std::ffi::{CStr, CString, c_char, c_int, c_void};
use std::marker::PhantomData;
use std::os::unix::ffi::OsStringExt;
use std::process::ExitCode;
use std::sync::Arc;

use serde::Serialize;
use serde::de::DeserializeOwned;

use crate::reply::{answer, guarded};
use crate::text::{borrowed, c_text};
use crate::{Error, Host, Result, config, json, sys};

/// An instance of the plugin: one entry the household set up, with its own configuration.
///
/// The host may call an instance from several threads at once, and every call may block.
pub trait Plugin: Send + Sync + Sized + 'static {
    /// The configuration of an instance. The host sends every field as text; the crate parses it into the type of the
    /// field, and lists and structures from JSON. An empty text is `None` for an [`Option`].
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

type InstanceCall<P> = Box<dyn Fn(&P, &str) -> Result<String> + Send + Sync>;
type TypeCall = Box<dyn Fn(&Host, &str) -> Result<String> + Send + Sync>;

enum Handler<P> {
    Instance(InstanceCall<P>),
    Type(TypeCall),
}

/// A plugin type and everything it can do. [`plugin`] makes one.
///
/// What is registered here is what the host knows the plugin can do; nothing else has to be listed.
pub struct PluginType<P> {
    type_id: CString,
    handlers: BTreeMap<CString, Handler<P>>,
    facts: serde_json::Map<String, serde_json::Value>,
    instance: PhantomData<fn() -> P>,
}

/// Describes the plugin type `type_id`, whose instances are `P`.
pub fn plugin<P: Plugin>(type_id: &str) -> PluginType<P> {
    PluginType {
        type_id: c_text(type_id),
        handlers: BTreeMap::new(),
        facts: serde_json::Map::new(),
        instance: PhantomData,
    }
}

impl<P: Plugin> PluginType<P> {
    /// Answers an operation of an instance by its name. The typed methods do the same; this one also reaches operations
    /// that are newer than the crate.
    #[must_use]
    pub fn on_instance<Q, R>(
        mut self,
        operation: &str,
        handler: impl Fn(&P, Q) -> Result<R> + Send + Sync + 'static,
    ) -> Self
    where
        Q: DeserializeOwned,
        R: Serialize,
    {
        let name = operation.to_owned();
        let call = move |instance: &P, request: &str| json::write(&handler(instance, json::request(&name, request)?)?);
        self.handlers
            .insert(c_text(operation), Handler::Instance(Box::new(call)));
        self
    }

    /// Answers an operation of the plugin type by its name.
    #[must_use]
    pub fn on_type<Q, R>(
        mut self,
        operation: &str,
        handler: impl Fn(&Host, Q) -> Result<R> + Send + Sync + 'static,
    ) -> Self
    where
        Q: DeserializeOwned,
        R: Serialize,
    {
        let name = operation.to_owned();
        let call = move |host: &Host, request: &str| json::write(&handler(host, json::request(&name, request)?)?);
        self.handlers.insert(c_text(operation), Handler::Type(Box::new(call)));
        self
    }

    /// Runs the plugin until the host stops it. This is the whole `main` of a plugin.
    #[must_use]
    pub fn run(self) -> ExitCode {
        let arguments: Vec<CString> = std::env::args_os()
            .filter_map(|argument| CString::new(argument.into_vec()).ok())
            .collect();
        let mut argv: Vec<*mut c_char> = arguments.iter().map(|argument| argument.as_ptr().cast_mut()).collect();
        let argc = argv.len() as c_int;
        argv.push(std::ptr::null_mut());
        let status = self.with_table(|table| unsafe { sys::reeve_run(table, argc, argv.as_mut_ptr()) });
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

    fn answer(&self, instance: Option<&P>, host: &Host, operation: &CStr, request: &str) -> Result<String> {
        match (self.handlers.get(operation), instance) {
            (Some(Handler::Instance(handler)), Some(instance)) => handler(instance, request),
            (Some(Handler::Type(handler)), _) => handler(host, request),
            _ => Err(Error::coded(
                "OPERATION_UNKNOWN",
                format!("the plugin does not answer '{}'", operation.to_string_lossy()),
            )),
        }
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
    let created: Created<P> = guarded(|| Ok(Arc::new(P::create(Host::new(host), config::read(&config_json)?)?)));
    unsafe { *instance = Box::into_raw(Box::new(created)).cast() };
    sys::REEVE_OK
}

unsafe fn instance_of<P: Plugin>(instance: *mut c_void) -> Created<P> {
    unsafe { &*instance.cast::<Created<P>>() }.clone()
}

unsafe extern "C" fn start<P: Plugin>(instance: *mut c_void, reply: *mut sys::reeve_reply) {
    unsafe { answer(reply, || json::write(&instance_of::<P>(instance)?.start()?)) }
}

unsafe extern "C" fn stop<P: Plugin>(instance: *mut c_void, reply: *mut sys::reeve_reply) {
    unsafe { answer(reply, || json::write(&instance_of::<P>(instance)?.stop()?)) }
}

unsafe extern "C" fn destroy<P: Plugin>(instance: *mut c_void) {
    let _ = guarded(|| {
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
                instance.as_deref(),
                &Host::new(host),
                operation,
                &borrowed(request_json),
            )
        });
    }
}
