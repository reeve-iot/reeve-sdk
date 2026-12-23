use std::borrow::Cow;
use std::ffi::{CStr, CString, c_char};

use crate::sys;

pub(crate) fn c_text(text: &str) -> CString {
    let without_nul = if text.contains('\0') {
        Cow::Owned(text.replace('\0', "\u{fffd}"))
    } else {
        Cow::Borrowed(text)
    };
    CString::new(without_nul.as_ref()).unwrap_or_default()
}

pub(crate) unsafe fn borrowed<'a>(text: *const c_char) -> Cow<'a, str> {
    if text.is_null() {
        Cow::Borrowed("")
    } else {
        unsafe { CStr::from_ptr(text) }.to_string_lossy()
    }
}

pub(crate) unsafe fn taken(text: *mut c_char) -> String {
    let copy = unsafe { borrowed(text) }.into_owned();
    if !text.is_null() {
        unsafe { sys::reeve_free(text) };
    }
    copy
}
