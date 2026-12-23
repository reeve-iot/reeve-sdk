use std::cell::RefCell;
use std::ffi::{c_char, c_int, c_void};
use std::sync::mpsc::{Receiver, Sender};
use std::time::Duration;

use serde_json::Value;

use super::handles::{HostHandle, close_reply};
use super::rules::check_plugin;
use super::{Table, optional, read_text, required};
use crate::text::c_text;
use crate::{Error, Level, Result, codes, sys};

pub(super) struct Stage {
    pub(super) opened: Sender<Result<Table>>,
    pub(super) closed: Receiver<()>,
}

thread_local! {
    pub(super) static STAGE: RefCell<Option<Stage>> = const { RefCell::new(None) };
    static LAST_ERROR: RefCell<Option<Error>> = const { RefCell::new(None) };
}

fn failed(error: Error) -> i32 {
    let status = status_of(&error);
    LAST_ERROR.set(Some(error));
    status
}

fn status_of(error: &Error) -> i32 {
    match error.code() {
        Some(codes::INVALID_ARGUMENT) => sys::REEVE_INVALID_ARGUMENT,
        Some(codes::INVALID_JSON) => sys::REEVE_INVALID_JSON,
        Some(codes::INVALID_STATE) => sys::REEVE_INVALID_STATE,
        Some(codes::INTERNAL) => sys::REEVE_INTERNAL,
        _ => sys::REEVE_FAILED,
    }
}

fn invalid(message: impl Into<String>) -> Error {
    Error::coded(codes::INVALID_ARGUMENT, message)
}

fn give(target: *mut *mut c_char, text: Option<&str>) {
    if !target.is_null() {
        let text = text.map_or(std::ptr::null_mut(), |text| c_text(text).into_raw());
        unsafe { *target = text };
    }
}

fn ask(host: *mut sys::reeve_host, operation: *const c_char, request: *const c_char) -> Result<String> {
    let host = HostHandle::find(host)?;
    host.ask(
        required("operation", operation)?,
        optional("request_json", request)?.unwrap_or("{}"),
    )
}

#[unsafe(no_mangle)]
extern "C" fn reeve_run(plugin: *const sys::reeve_plugin, _argc: c_int, _argv: *mut *mut c_char) -> i32 {
    let Some(stage) = STAGE.take() else {
        let message = "reeve_run was called a second time or outside of a harness.";
        return failed(Error::coded(codes::INVALID_STATE, message));
    };
    if let Err(error) = check_plugin(plugin) {
        let _ = stage.opened.send(Err(error.clone()));
        return failed(error);
    }
    if stage.opened.send(Ok(Table(unsafe { *plugin }))).is_ok() {
        let _ = stage.closed.recv();
    }
    sys::REEVE_OK
}

#[unsafe(no_mangle)]
extern "C" fn reeve_call(
    host: *mut sys::reeve_host,
    operation: *const c_char,
    request_json: *const c_char,
    response_json: *mut *mut c_char,
) -> i32 {
    give(response_json, None);
    match ask(host, operation, request_json) {
        Ok(response) => {
            give(response_json, Some(&response));
            sys::REEVE_OK
        }
        Err(error) => failed(error),
    }
}

struct Waiting(*mut c_void);
unsafe impl Send for Waiting {}

#[unsafe(no_mangle)]
extern "C" fn reeve_call_async(
    host: *mut sys::reeve_host,
    operation: *const c_char,
    request_json: *const c_char,
    done: Option<sys::reeve_done>,
    state: *mut c_void,
) -> i32 {
    match begin_ask(host, operation, request_json, done, Waiting(state)) {
        Ok(()) => sys::REEVE_OK,
        Err(error) => failed(error),
    }
}

fn begin_ask(
    host: *mut sys::reeve_host,
    operation: *const c_char,
    request: *const c_char,
    done: Option<sys::reeve_done>,
    state: Waiting,
) -> Result<()> {
    let done = done.ok_or_else(|| invalid("done is NULL."))?;
    let host = HostHandle::find(host)?;
    let operation = required("operation", operation)?.to_owned();
    let request = optional("request_json", request)?.unwrap_or("{}").to_owned();
    std::thread::spawn(move || {
        let state = state;
        match host.ask(&operation, &request) {
            Ok(response) => {
                let response = c_text(&response);
                unsafe { done(state.0, sys::REEVE_OK, response.as_ptr(), std::ptr::null()) }
            }
            Err(error) => {
                let status = status_of(&error);
                let error = c_text(&error.to_json());
                unsafe { done(state.0, status, std::ptr::null(), error.as_ptr()) }
            }
        }
    });
    Ok(())
}

#[unsafe(no_mangle)]
extern "C" fn reeve_reply_ok(reply: *mut sys::reeve_reply, response_json: *const c_char) {
    let response = || {
        let response = optional("response_json", response_json)?.unwrap_or("{}");
        read_text::<Value>("response_json", response)?;
        Ok(response.to_owned())
    };
    close_reply(reply, response());
}

#[unsafe(no_mangle)]
extern "C" fn reeve_reply_fail(
    reply: *mut sys::reeve_reply,
    code: *const c_char,
    message: *const c_char,
    details_json: *const c_char,
) {
    let failure = || {
        let message = optional("message", message)?.unwrap_or("The plugin gave no reason.");
        let error = match optional("code", code)? {
            Some(code) => Error::coded(code, message),
            None => Error::new(message),
        };
        Ok(match optional("details_json", details_json)? {
            Some(details) => error.with_details(read_text("details_json", details)?),
            None => error,
        })
    };
    close_reply(reply, Err(failure().unwrap_or_else(|error: Error| error)));
}

#[unsafe(no_mangle)]
extern "C" fn reeve_cancelled(host: *mut sys::reeve_host, wait_ms: i32) -> i32 {
    let Ok(time) = wait_ms.try_into().map(Duration::from_millis) else {
        return failed(invalid("wait_ms is negative."));
    };
    match HostHandle::find(host) {
        Ok(host) => host.wait_cancelled(time).into(),
        Err(error) => failed(error),
    }
}

#[unsafe(no_mangle)]
extern "C" fn reeve_log(host: *mut sys::reeve_host, level: i32, message: *const c_char) {
    let log = || {
        let level = Level::from_number(level).ok_or_else(|| invalid(format!("{level} is not a level of the log.")))?;
        let host = HostHandle::find(host)?;
        host.state.log(level, required("message", message)?);
        Ok(())
    };
    if let Err(error) = log() {
        failed(error);
    }
}

#[unsafe(no_mangle)]
extern "C" fn reeve_free(text: *mut c_char) {
    if !text.is_null() {
        drop(unsafe { std::ffi::CString::from_raw(text) });
    }
}

#[unsafe(no_mangle)]
extern "C" fn reeve_last_error(error_json: *mut *mut c_char) -> i32 {
    if error_json.is_null() {
        return failed(invalid("error_json is NULL."));
    }
    let error = LAST_ERROR.with_borrow(|error| error.as_ref().map(Error::to_json));
    give(error_json, error.as_deref());
    sys::REEVE_OK
}

#[unsafe(no_mangle)]
extern "C" fn reeve_sdk_version() -> *const c_char {
    concat!(env!("CARGO_PKG_VERSION"), "\0").as_ptr().cast()
}
