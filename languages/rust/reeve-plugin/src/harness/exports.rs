use std::cell::RefCell;
use std::ffi::{c_char, c_int, c_void};
use std::sync::mpsc::{Receiver, Sender};
use std::time::Duration;

use super::handles::{HostHandle, close_reply};
use super::{Table, optional};
use crate::text::{borrowed, c_text};
use crate::{Error, Level, Result, sys};

pub(super) struct Stage {
    pub(super) opened: Sender<Table>,
    pub(super) closed: Receiver<()>,
}

thread_local! {
    pub(super) static STAGE: RefCell<Option<Stage>> = const { RefCell::new(None) };
    static LAST_ERROR: RefCell<Option<Error>> = const { RefCell::new(None) };
}

fn failed(error: Error) -> i32 {
    LAST_ERROR.set(Some(error));
    sys::REEVE_FAILED
}

fn give(target: *mut *mut c_char, text: Option<&str>) {
    if !target.is_null() {
        let text = text.map_or(std::ptr::null_mut(), |text| c_text(text).into_raw());
        unsafe { *target = text };
    }
}

fn ask(host: *mut sys::reeve_host, operation: *const c_char, request: *const c_char) -> Result<String> {
    let (operation, request) = unsafe { (borrowed(operation), borrowed(request)) };
    HostHandle::find(host)?.state.ask(&operation, &request)
}

#[unsafe(no_mangle)]
extern "C" fn reeve_run(plugin: *const sys::reeve_plugin, _argc: c_int, _argv: *mut *mut c_char) -> i32 {
    match STAGE.take() {
        Some(stage) => {
            if stage.opened.send(Table(unsafe { *plugin })).is_ok() {
                let _ = stage.closed.recv();
            }
            sys::REEVE_OK
        }
        None => failed(Error::new("reeve_run was called outside of a harness")),
    }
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
    let Some(done) = done else {
        return failed(Error::new("done is missing"));
    };
    let scope = match HostHandle::find(host) {
        Ok(scope) => scope,
        Err(error) => return failed(error),
    };
    let (operation, request) = unsafe { (borrowed(operation).into_owned(), borrowed(request_json).into_owned()) };
    let state = Waiting(state);
    std::thread::spawn(move || {
        let state = state;
        match scope.state.ask(&operation, &request) {
            Ok(response) => {
                let response = c_text(&response);
                unsafe { done(state.0, sys::REEVE_OK, response.as_ptr(), std::ptr::null()) }
            }
            Err(error) => {
                let error = c_text(&error.to_json());
                unsafe { done(state.0, sys::REEVE_FAILED, std::ptr::null(), error.as_ptr()) }
            }
        }
    });
    sys::REEVE_OK
}

#[unsafe(no_mangle)]
extern "C" fn reeve_reply_ok(reply: *mut sys::reeve_reply, response_json: *const c_char) {
    close_reply(reply, Ok(unsafe { borrowed(response_json) }.into_owned()));
}

#[unsafe(no_mangle)]
extern "C" fn reeve_reply_fail(
    reply: *mut sys::reeve_reply,
    code: *const c_char,
    message: *const c_char,
    details_json: *const c_char,
) {
    let text = |text| unsafe { borrowed(text) };
    let error = match optional(code) {
        Some(code) => Error::coded(code, text(message)),
        None => Error::new(text(message)),
    };
    let error = match optional(details_json).and_then(|details| serde_json::from_str(&details).ok()) {
        Some(details) => error.with_details(details),
        None => error,
    };
    close_reply(reply, Err(error));
}

#[unsafe(no_mangle)]
extern "C" fn reeve_cancelled(host: *mut sys::reeve_host, wait_ms: i32) -> i32 {
    match HostHandle::find(host) {
        Ok(scope) => {
            let time = Duration::from_millis(wait_ms.max(0).unsigned_abs().into());
            scope.wait_cancelled(time).into()
        }
        Err(error) => failed(error),
    }
}

#[unsafe(no_mangle)]
extern "C" fn reeve_log(host: *mut sys::reeve_host, level: i32, message: *const c_char) {
    if let Ok(scope) = HostHandle::find(host) {
        scope
            .state
            .log(Level::from_number(level), unsafe { borrowed(message) }.into_owned());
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
    let error = LAST_ERROR.with_borrow(|error| error.as_ref().map(Error::to_json));
    give(error_json, error.as_deref());
    sys::REEVE_OK
}

#[unsafe(no_mangle)]
extern "C" fn reeve_sdk_version() -> *const c_char {
    concat!(env!("CARGO_PKG_VERSION"), "\0").as_ptr().cast()
}
