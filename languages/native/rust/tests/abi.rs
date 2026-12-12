use std::ffi::{c_char, c_void, CStr};
use std::ptr;

use reeve_native_sys::*;

unsafe extern "C" fn no_snapshot(_: *mut c_void, _: *mut reeve_reply) {}

unsafe extern "C" fn no_command(_: *mut c_void, _: *const c_char, _: *mut reeve_command) {}

fn callbacks() -> reeve_session_callbacks {
    reeve_session_callbacks {
        struct_size: std::mem::size_of::<reeve_session_callbacks>() as u32,
        user_data: ptr::null_mut(),
        build_snapshot: Some(no_snapshot),
        handle_command: Some(no_command),
        on_event: None,
    }
}

fn config(gateway_url: &CStr) -> reeve_session_config {
    reeve_session_config {
        struct_size: std::mem::size_of::<reeve_session_config>() as u32,
        gateway_url: gateway_url.as_ptr(),
        workload_token: c"rwt_test".as_ptr(),
        instance_id: c"6f1d3c2a-8b4e-4f7a-9c1d-2e3f4a5b6c7d".as_ptr(),
        app_version: c"1.0.0".as_ptr(),
        spec_hash: c"sha256:test".as_ptr(),
        api_schema: ptr::null(),
    }
}

fn last_error() -> String {
    let message = unsafe { reeve_last_error() };
    assert!(!message.is_null(), "an error status must leave a message");
    unsafe { CStr::from_ptr(message) }.to_string_lossy().into_owned()
}

fn create(gateway_url: &CStr) -> *mut reeve_session {
    let mut session = ptr::null_mut();
    let status = unsafe { reeve_session_create(&config(gateway_url), &callbacks(), &mut session) };
    assert_eq!(status, REEVE_OK, "{}", last_error());
    session
}

#[test]
fn the_library_implements_the_abi_major_these_bindings_were_written_for() {
    let version = unsafe { reeve_abi_version() };
    assert_eq!(version >> 16, REEVE_ABI_VERSION_MAJOR);
    assert!(version & 0xffff >= REEVE_ABI_VERSION_MINOR);
}

#[test]
fn the_library_names_the_sdk_release_it_was_built_from() {
    let version = unsafe { CStr::from_ptr(reeve_sdk_version()) }.to_str().unwrap().to_owned();
    let parts: Vec<_> = version.split('.').collect();
    assert_eq!(parts.len(), 3, "{version}");
    assert!(parts.iter().all(|part| part.parse::<u32>().is_ok()), "{version}");
}

#[test]
fn a_gateway_url_that_is_not_a_websocket_url_is_refused() {
    let mut session = ptr::null_mut();
    let status = unsafe { reeve_session_create(&config(c"http://gateway"), &callbacks(), &mut session) };
    assert_eq!(status, REEVE_ERROR_INVALID_ARGUMENT);
    assert!(last_error().contains("gateway_url"));
    assert!(session.is_null());
}

#[test]
fn a_config_from_an_unknown_layout_is_refused() {
    let mut short = config(c"ws://127.0.0.1:9/ws");
    short.struct_size = 8;
    let mut session = ptr::null_mut();
    let status = unsafe { reeve_session_create(&short, &callbacks(), &mut session) };
    assert_eq!(status, REEVE_ERROR_INVALID_ARGUMENT);
    assert!(last_error().contains("struct_size"));
}

#[test]
fn a_session_without_a_command_handler_is_refused() {
    let mut partial = callbacks();
    partial.handle_command = None;
    let mut session = ptr::null_mut();
    let status = unsafe { reeve_session_create(&config(c"ws://127.0.0.1:9/ws"), &partial, &mut session) };
    assert_eq!(status, REEVE_ERROR_INVALID_ARGUMENT);
    assert!(last_error().contains("handle_command"));
}

#[test]
fn the_environment_variant_names_the_first_missing_variable() {
    let mut session = ptr::null_mut();
    let status = unsafe { reeve_session_create_from_environment(&callbacks(), &mut session) };
    assert_eq!(status, REEVE_ERROR_INVALID_ARGUMENT);
    assert!(last_error().contains("REEVE_GATEWAY_URL"));
}

#[test]
fn published_messages_are_checked_before_they_are_queued() {
    let session = create(c"ws://127.0.0.1:9/ws");
    unsafe {
        assert_eq!(reeve_session_publish_state(session, c"{not json".as_ptr()), REEVE_ERROR_INVALID_JSON);
        assert_eq!(
            reeve_session_publish_state(session, c"{\"telemetry\":{\"on\":true}}".as_ptr()),
            REEVE_ERROR_INVALID_ARGUMENT
        );
        assert!(last_error().contains("externalId"));
        assert_eq!(
            reeve_session_publish_data(session, c"state".as_ptr(), c"{}".as_ptr()),
            REEVE_ERROR_INVALID_ARGUMENT
        );
        assert!(last_error().contains("reserved"));
        assert_eq!(
            reeve_session_publish_state(session, c"{\"externalId\":\"lamp-1\",\"telemetry\":{\"on\":true}}".as_ptr()),
            REEVE_OK
        );
        assert!(reeve_last_error().is_null());
        assert_eq!(reeve_session_free(session), REEVE_OK);
    }
}

#[test]
fn a_freed_session_handle_is_dead() {
    let session = create(c"ws://127.0.0.1:9/ws");
    unsafe {
        assert_eq!(reeve_session_free(session), REEVE_OK);
        assert_eq!(reeve_session_free(session), REEVE_ERROR_INVALID_HANDLE);
        assert_eq!(reeve_session_start(session), REEVE_ERROR_INVALID_HANDLE);
    }
}

#[test]
fn a_stopped_session_cannot_be_started_again() {
    let session = create(c"ws://127.0.0.1:9/ws");
    unsafe {
        assert_eq!(reeve_session_stop(session), REEVE_OK);
        assert_eq!(reeve_session_stop(session), REEVE_OK);
        assert_eq!(reeve_session_start(session), REEVE_ERROR_INVALID_STATE);
        assert_eq!(reeve_session_free(session), REEVE_OK);
    }
}

#[test]
fn a_command_handle_that_was_never_issued_is_refused() {
    let bogus = 0x7fff_0000usize as *mut reeve_command;
    let status = unsafe { reeve_command_respond(bogus, c"{\"success\":true}".as_ptr()) };
    assert_eq!(status, REEVE_ERROR_INVALID_HANDLE);
}
