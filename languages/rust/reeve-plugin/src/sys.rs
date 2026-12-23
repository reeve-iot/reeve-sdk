//! The functions and types of `reeve.h` as they are.
//!
//! A plugin needs them only for something the rest of the crate does not offer. The rules for pointers, threads and
//! errors are in the header.
//!
//! This module follows the header and is outside of the version promise of the crate: it can change in any release.

#![allow(non_camel_case_types)]

use std::ffi::{c_char, c_int, c_void};
use std::marker::{PhantomData, PhantomPinned};

/// The version of the interface this crate is written for.
pub const REEVE_ABI: u32 = 1;

/// The status of a call that worked.
pub const REEVE_OK: i32 = 0;
/// A pointer is null, a text is not UTF-8 or a number is out of range.
pub const REEVE_INVALID_ARGUMENT: i32 = -1;
/// A text is not JSON or lacks a required member.
pub const REEVE_INVALID_JSON: i32 = -2;
/// The host is no longer alive, or the plugin already runs.
pub const REEVE_INVALID_STATE: i32 = -3;
/// The host answered with a failure.
pub const REEVE_FAILED: i32 = -4;
/// The library itself failed.
pub const REEVE_INTERNAL: i32 = -100;

/// Whom a call to the host is made for: an instance, a scope or one run.
#[repr(C)]
pub struct reeve_host {
    _opaque: [u8; 0],
    _marker: PhantomData<(*mut u8, PhantomPinned)>,
}

/// The answer the host waits for. It is given exactly once, from any thread.
#[repr(C)]
pub struct reeve_reply {
    _opaque: [u8; 0],
    _marker: PhantomData<(*mut u8, PhantomPinned)>,
}

/// Tells how a call of [`reeve_call_async`] ended.
pub type reeve_done =
    unsafe extern "C" fn(state: *mut c_void, status: i32, response_json: *const c_char, error_json: *const c_char);

/// What the plugin gives the library: its type, the operations it answers and its callbacks.
#[repr(C)]
#[derive(Clone, Copy)]
pub struct reeve_plugin {
    /// The size of this structure.
    pub struct_size: u32,
    /// The plugin type, as in the manifest.
    pub plugin_type_id: *const c_char,
    /// The names of the operations that `call` answers, ended by a null pointer.
    pub operations: *const *const c_char,
    /// Fixed facts as JSON, or null.
    pub facts_json: *const c_char,
    /// Handed back to `create` and `call`.
    pub user: *mut c_void,
    /// Makes an instance.
    pub create: Option<
        unsafe extern "C" fn(
            user: *mut c_void,
            host: *mut reeve_host,
            config_json: *const c_char,
            instance: *mut *mut c_void,
        ) -> i32,
    >,
    /// Starts an instance.
    pub start: Option<unsafe extern "C" fn(instance: *mut c_void, reply: *mut reeve_reply)>,
    /// Stops an instance.
    pub stop: Option<unsafe extern "C" fn(instance: *mut c_void, reply: *mut reeve_reply)>,
    /// Frees an instance.
    pub destroy: Option<unsafe extern "C" fn(instance: *mut c_void)>,
    /// Answers an operation. `instance` is null for an operation of the type.
    pub call: Option<
        unsafe extern "C" fn(
            user: *mut c_void,
            instance: *mut c_void,
            host: *mut reeve_host,
            operation: *const c_char,
            request_json: *const c_char,
            reply: *mut reeve_reply,
        ),
    >,
}

unsafe extern "C" {
    /// Runs the plugin until the host stops it.
    pub fn reeve_run(plugin: *const reeve_plugin, argc: c_int, argv: *mut *mut c_char) -> i32;
    /// Asks the host and waits for the answer.
    pub fn reeve_call(
        host: *mut reeve_host,
        operation: *const c_char,
        request_json: *const c_char,
        response_json: *mut *mut c_char,
    ) -> i32;
    /// Asks the host and gives the answer to `done`.
    pub fn reeve_call_async(
        host: *mut reeve_host,
        operation: *const c_char,
        request_json: *const c_char,
        done: Option<reeve_done>,
        state: *mut c_void,
    ) -> i32;
    /// Answers with success.
    pub fn reeve_reply_ok(reply: *mut reeve_reply, response_json: *const c_char);
    /// Answers with a failure.
    pub fn reeve_reply_fail(
        reply: *mut reeve_reply,
        code: *const c_char,
        message: *const c_char,
        details_json: *const c_char,
    );
    /// Waits up to `wait_ms` and returns 1 once the caller has given up.
    pub fn reeve_cancelled(host: *mut reeve_host, wait_ms: i32) -> i32;
    /// Writes a line to the log.
    pub fn reeve_log(host: *mut reeve_host, level: i32, message: *const c_char);
    /// Frees text that the library returned.
    pub fn reeve_free(text: *mut c_char);
    /// The last failure of this thread as JSON.
    pub fn reeve_last_error(error_json: *mut *mut c_char) -> i32;
    /// The version of the SDK the library was built from.
    pub fn reeve_sdk_version() -> *const c_char;
}
