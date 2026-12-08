#ifndef REEVE_H
#define REEVE_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

/**
 * libreeve: the Reeve plugin SDK as a C library (NativeAOT, linux-x64 and linux-arm64).
 *
 * Strings are NUL-terminated UTF-8. Every string the caller passes is read during the call and never kept.
 * Every string the library passes to a callback is valid only until that callback returns.
 * Messages cross the boundary as the JSON of the Reeve session protocol (camelCase, nulls omitted).
 *
 * A function returning int32_t returns REEVE_OK, a positive notice or a negative error. After an error,
 * reeve_last_error() on the same thread describes it.
 */

#define REEVE_ABI_VERSION_MAJOR 1
#define REEVE_ABI_VERSION_MINOR 0
#define REEVE_ABI_VERSION ((REEVE_ABI_VERSION_MAJOR << 16) | REEVE_ABI_VERSION_MINOR)

#define REEVE_OK 0
/** The frame was dropped because the outbound queue is full; the next snapshot repairs device state and health. */
#define REEVE_FRAME_DROPPED 1
#define REEVE_ERROR_INVALID_ARGUMENT (-1)
#define REEVE_ERROR_INVALID_JSON (-2)
#define REEVE_ERROR_INVALID_HANDLE (-3)
#define REEVE_ERROR_INVALID_STATE (-4)
/** A function that waits for callbacks to return was called from inside a callback. */
#define REEVE_ERROR_REENTRANT_CALL (-5)
#define REEVE_ERROR_INTERNAL (-100)

#define REEVE_EVENT_SESSION_ESTABLISHED 1
#define REEVE_EVENT_SNAPSHOT_SENT 2
#define REEVE_EVENT_CONNECT_FAILED 3
#define REEVE_EVENT_SESSION_FAULTED 4
#define REEVE_EVENT_RECONNECT_SCHEDULED 5
#define REEVE_EVENT_REAUTH_REQUESTED 6
#define REEVE_EVENT_SERVER_CLOSED 7
#define REEVE_EVENT_PRE_HANDSHAKE_FRAME_DROPPED 8

typedef struct reeve_session reeve_session;
typedef struct reeve_reply reeve_reply;
typedef struct reeve_command reeve_command;

/** Builds the full current state. Call reeve_reply_snapshot(reply, json) before returning; reply dies on return. */
typedef void (*reeve_build_snapshot_fn)(void *user_data, reeve_reply *reply);

/**
 * Receives an AdapterCommand as JSON. Answer it exactly once with reeve_command_respond, from any thread, now or
 * later, also after the session stopped. Never block here on work that needs the session.
 */
typedef void (*reeve_handle_command_fn)(void *user_data, const char *command_json, reeve_command *command);

/** A REEVE_EVENT_* with an optional human-readable detail. */
typedef void (*reeve_event_fn)(void *user_data, int32_t event, const char *detail);

typedef struct reeve_session_config {
    /** sizeof(reeve_session_config). */
    uint32_t struct_size;
    /** ws:// or wss:// URL of the workload gateway (REEVE_GATEWAY_URL). */
    const char *gateway_url;
    /** The per-instance workload token (REEVE_WORKLOAD_TOKEN), sent only as a bearer header. */
    const char *workload_token;
    const char *instance_id;
    const char *app_version;
    const char *spec_hash;
    /** May be NULL. */
    const char *api_schema;
} reeve_session_config;

/**
 * Callbacks run on library threads, possibly several at once. user_data must stay valid until
 * reeve_session_stop or reeve_session_free returns; after that no callback runs.
 */
typedef struct reeve_session_callbacks {
    /** sizeof(reeve_session_callbacks). */
    uint32_t struct_size;
    void *user_data;
    reeve_build_snapshot_fn build_snapshot;
    reeve_handle_command_fn handle_command;
    /** May be NULL. */
    reeve_event_fn on_event;
} reeve_session_callbacks;

/** (major << 16) | minor of the ABI the loaded library implements. Refuse a different major. */
uint32_t reeve_abi_version(void);

/** The SDK version the library was built from. Static; never freed. */
const char *reeve_sdk_version(void);

/** The message of the last error on this thread, or NULL. Valid until the next reeve_ call on this thread. */
const char *reeve_last_error(void);

/** Creates a session client; it does not connect until reeve_session_start. */
int32_t reeve_session_create(const reeve_session_config *config, const reeve_session_callbacks *callbacks,
                             reeve_session **session);

/** Creates a session client from REEVE_GATEWAY_URL, REEVE_WORKLOAD_TOKEN, REEVE_INSTANCE_ID, REEVE_APP_VERSION,
 * REEVE_SPEC_HASH and REEVE_API_SCHEMA, the variables a Reeve workload receives. */
int32_t reeve_session_create_from_environment(const reeve_session_callbacks *callbacks, reeve_session **session);

/** Connects in the background: HELLO, snapshot, serve, reconnect with backoff until stopped. */
int32_t reeve_session_start(reeve_session *session);

/** Publishes a DeviceStateMessage. Returns REEVE_OK or REEVE_FRAME_DROPPED. */
int32_t reeve_session_publish_state(reeve_session *session, const char *state_json);

/** Publishes a DiscoveredDeviceMessage. Returns REEVE_OK or REEVE_FRAME_DROPPED. */
int32_t reeve_session_publish_discovered(reeve_session *session, const char *discovered_json);

/** Publishes an AdapterHealthMessage; the last one is re-sent after every snapshot. */
int32_t reeve_session_publish_health(reeve_session *session, const char *health_json);

/** Publishes a plugin-private DATA frame. A dropped frame is not repaired by a snapshot. */
int32_t reeve_session_publish_data(reeve_session *session, const char *data_kind, const char *payload_json);

/** Stops the session and waits until no callback runs. Idempotent. Not from inside a callback. */
int32_t reeve_session_stop(reeve_session *session);

/** Stops the session if needed and releases the handle. Not from inside a callback. */
int32_t reeve_session_free(reeve_session *session);

/** Answers build_snapshot with a SnapshotPayload JSON: {"devices":[...],"states":[...]}. */
int32_t reeve_reply_snapshot(reeve_reply *reply, const char *snapshot_json);

/** Answers a command with an AdapterCommandResponse JSON; the library sets correlationId. Releases the handle. */
int32_t reeve_command_respond(reeve_command *command, const char *response_json);

#ifdef __cplusplus
}
#endif

#endif
