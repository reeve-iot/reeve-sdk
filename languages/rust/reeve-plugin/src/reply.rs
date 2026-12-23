use std::any::Any;
use std::panic::{AssertUnwindSafe, catch_unwind};

use crate::text::c_text;
use crate::{Error, Result, sys};

pub(crate) unsafe fn answer(reply: *mut sys::reeve_reply, work: impl FnOnce() -> Result<String>) {
    match guarded("the plugin", work) {
        Ok(response) => {
            let response = c_text(&response);
            unsafe { sys::reeve_reply_ok(reply, response.as_ptr()) }
        }
        Err(error) => {
            let message = c_text(error.message());
            let code = error.code().map(c_text);
            let details = error.details().map(|details| c_text(&details.to_string()));
            let pointer = |text: &Option<_>| text.as_deref().map_or(std::ptr::null(), std::ffi::CStr::as_ptr);
            unsafe { sys::reeve_reply_fail(reply, pointer(&code), message.as_ptr(), pointer(&details)) }
        }
    }
}

pub(crate) fn guarded<T>(who: &str, work: impl FnOnce() -> Result<T>) -> Result<T> {
    catch_unwind(AssertUnwindSafe(work)).unwrap_or_else(|panic| Err(panicked(who, panic.as_ref())))
}

fn panicked(who: &str, panic: &(dyn Any + Send)) -> Error {
    let message = panic
        .downcast_ref::<String>()
        .map(String::as_str)
        .or_else(|| panic.downcast_ref::<&str>().copied())
        .unwrap_or("no message");
    Error::new(format!("{who} panicked: {message}"))
}
