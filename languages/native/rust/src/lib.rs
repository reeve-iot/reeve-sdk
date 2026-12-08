//! Raw FFI bindings to `libreeve`, the Reeve plugin SDK built as a NativeAOT shared library.
//!
//! The C header `reeve.h`, shipped next to the library, is the contract these declarations mirror. Strings are
//! NUL-terminated UTF-8, messages are the JSON of the Reeve session protocol, and every function that returns `i32`
//! returns [`REEVE_OK`], a positive notice or a negative error described by [`reeve_last_error`].

#![allow(non_camel_case_types)]

use std::ffi::{c_char, c_void};

/// The ABI major these bindings were written for.
pub const REEVE_ABI_VERSION_MAJOR: u32 = 1;
/// The ABI minor these bindings were written for.
pub const REEVE_ABI_VERSION_MINOR: u32 = 0;

/// Success.
pub const REEVE_OK: i32 = 0;
/// The frame was dropped because the outbound queue is full; the next snapshot repairs device state and health.
pub const REEVE_FRAME_DROPPED: i32 = 1;
/// An argument is NULL, blank, not UTF-8 or out of range.
pub const REEVE_ERROR_INVALID_ARGUMENT: i32 = -1;
/// A JSON argument does not parse as the expected message.
pub const REEVE_ERROR_INVALID_JSON: i32 = -2;
/// A handle is not live.
pub const REEVE_ERROR_INVALID_HANDLE: i32 = -3;
/// The call does not fit the object's state.
pub const REEVE_ERROR_INVALID_STATE: i32 = -4;
/// A function that waits for callbacks to return was called from inside a callback.
pub const REEVE_ERROR_REENTRANT_CALL: i32 = -5;
/// An unexpected failure inside the library.
pub const REEVE_ERROR_INTERNAL: i32 = -100;

/// The session handshake completed.
pub const REEVE_EVENT_SESSION_ESTABLISHED: i32 = 1;
/// A full snapshot was sent.
pub const REEVE_EVENT_SNAPSHOT_SENT: i32 = 2;
/// A connect attempt failed before the handshake.
pub const REEVE_EVENT_CONNECT_FAILED: i32 = 3;
/// An established session ended with an error and will be retried.
pub const REEVE_EVENT_SESSION_FAULTED: i32 = 4;
/// A reconnect was scheduled.
pub const REEVE_EVENT_RECONNECT_SCHEDULED: i32 = 5;
/// The gateway asked the client to present its credentials again.
pub const REEVE_EVENT_REAUTH_REQUESTED: i32 = 6;
/// The gateway closed the session.
pub const REEVE_EVENT_SERVER_CLOSED: i32 = 7;
/// A frame that arrived before the handshake completed was dropped.
pub const REEVE_EVENT_PRE_HANDSHAKE_FRAME_DROPPED: i32 = 8;

/// An opaque session client.
#[repr(C)]
pub struct reeve_session {
    _private: [u8; 0],
}

/// An opaque reply slot, valid only during the `build_snapshot` callback that received it.
#[repr(C)]
pub struct reeve_reply {
    _private: [u8; 0],
}

/// An opaque inbound command, live until it is answered with [`reeve_command_respond`].
#[repr(C)]
pub struct reeve_command {
    _private: [u8; 0],
}

/// Builds the full current state and answers it with [`reeve_reply_snapshot`] before returning.
pub type reeve_build_snapshot_fn = unsafe extern "C" fn(user_data: *mut c_void, reply: *mut reeve_reply);
/// Receives an `AdapterCommand` as JSON; answer it exactly once with [`reeve_command_respond`].
pub type reeve_handle_command_fn =
    unsafe extern "C" fn(user_data: *mut c_void, command_json: *const c_char, command: *mut reeve_command);
/// Receives a `REEVE_EVENT_*` with an optional detail.
pub type reeve_event_fn = unsafe extern "C" fn(user_data: *mut c_void, event: i32, detail: *const c_char);

/// The gateway connection and the identity the HELLO frame carries.
#[repr(C)]
pub struct reeve_session_config {
    /// `size_of::<reeve_session_config>()`.
    pub struct_size: u32,
    /// The `ws://` or `wss://` URL of the workload gateway.
    pub gateway_url: *const c_char,
    /// The per-instance workload token.
    pub workload_token: *const c_char,
    /// The workload instance id.
    pub instance_id: *const c_char,
    /// The adapter's application version.
    pub app_version: *const c_char,
    /// The spec hash the HELLO frame echoes.
    pub spec_hash: *const c_char,
    /// The API schema tag, or NULL.
    pub api_schema: *const c_char,
}

/// The callbacks a session calls on library threads, possibly several at once.
#[repr(C)]
pub struct reeve_session_callbacks {
    /// `size_of::<reeve_session_callbacks>()`.
    pub struct_size: u32,
    /// Passed back to every callback; must stay valid until the session is stopped.
    pub user_data: *mut c_void,
    /// Required.
    pub build_snapshot: Option<reeve_build_snapshot_fn>,
    /// Required.
    pub handle_command: Option<reeve_handle_command_fn>,
    /// Optional.
    pub on_event: Option<reeve_event_fn>,
}

extern "C" {
    /// `(major << 16) | minor` of the ABI the loaded library implements.
    pub fn reeve_abi_version() -> u32;
    /// The SDK version the library was built from; static.
    pub fn reeve_sdk_version() -> *const c_char;
    /// The last error on this thread, or NULL; valid until the next call on this thread.
    pub fn reeve_last_error() -> *const c_char;
    /// Creates a session client.
    pub fn reeve_session_create(
        config: *const reeve_session_config,
        callbacks: *const reeve_session_callbacks,
        session: *mut *mut reeve_session,
    ) -> i32;
    /// Creates a session client from the `REEVE_*` workload environment.
    pub fn reeve_session_create_from_environment(
        callbacks: *const reeve_session_callbacks,
        session: *mut *mut reeve_session,
    ) -> i32;
    /// Connects in the background and keeps the session up until stopped.
    pub fn reeve_session_start(session: *mut reeve_session) -> i32;
    /// Publishes a `DeviceStateMessage`.
    pub fn reeve_session_publish_state(session: *mut reeve_session, state_json: *const c_char) -> i32;
    /// Publishes a `DiscoveredDeviceMessage`.
    pub fn reeve_session_publish_discovered(session: *mut reeve_session, discovered_json: *const c_char) -> i32;
    /// Publishes an `AdapterHealthMessage`.
    pub fn reeve_session_publish_health(session: *mut reeve_session, health_json: *const c_char) -> i32;
    /// Publishes a plugin-private DATA frame.
    pub fn reeve_session_publish_data(
        session: *mut reeve_session,
        data_kind: *const c_char,
        payload_json: *const c_char,
    ) -> i32;
    /// Stops the session and waits until no callback runs.
    pub fn reeve_session_stop(session: *mut reeve_session) -> i32;
    /// Stops the session if needed and releases the handle.
    pub fn reeve_session_free(session: *mut reeve_session) -> i32;
    /// Answers `build_snapshot` with a `SnapshotPayload` JSON.
    pub fn reeve_reply_snapshot(reply: *mut reeve_reply, snapshot_json: *const c_char) -> i32;
    /// Answers a command with an `AdapterCommandResponse` JSON and releases the handle.
    pub fn reeve_command_respond(command: *mut reeve_command, response_json: *const c_char) -> i32;
}
