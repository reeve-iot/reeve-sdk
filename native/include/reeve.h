/*
 * The interface between Reeve and a native plugin.
 *
 * A native plugin is a program that fills in a `reeve_plugin` and hands it to `reeve_run` in its `main`. It links
 * `libreeve.so.1`; the program runs next to the real library on the host, the SDK has a stub to link against.
 *
 * Everything beyond the life of an instance is an operation: a name, a request and an answer, both JSON. The host asks the
 * plugin through `call`, the plugin asks the host with `reeve_call`. The README in the folder above lists the operations,
 * `operations.json` has a JSON schema for each.
 *
 * Rules that hold everywhere:
 *
 * - Text is UTF-8 and ends with a zero byte. JSON is camel case, enums are written by name, members that are null may be left
 *   out, and members a reader does not know are ignored. Bytes inside JSON are base64.
 * - A time is RFC 3339 and says its offset, such as "2026-01-31T12:00:00Z".
 * - Enums get new values and records that are told apart by a member, such as the states of devices by `type`, get new kinds.
 *   Take one you do not know without failing on the whole text.
 * - A function returns REEVE_OK or a negative status. After a negative status `reeve_last_error` says more, on the same thread.
 * - A pointer you pass in is read before the function returns. A pointer you are handed in a callback is valid until the
 *   callback returns. Text the library gives you is yours and is freed with `reeve_free`.
 * - The callbacks come on threads of the library, several at once, and may block: each runs on a thread of its own.
 * - A callback must not let an exception or a panic out. Catch it and answer with `reeve_reply_fail`.
 * - All functions may be called from any thread.
 */
#ifndef REEVE_H
#define REEVE_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

/* The version of this interface. It changes together with the number in the name of the library. */
#define REEVE_ABI 1

/* What the functions return. */
#define REEVE_OK 0
#define REEVE_INVALID_ARGUMENT (-1) /* a pointer is NULL, a text is not UTF-8 or a number is out of range */
#define REEVE_INVALID_JSON (-2)     /* a text is not JSON or lacks a required member */
#define REEVE_INVALID_STATE (-3)    /* the reeve_host is no longer alive, or the plugin already runs */
#define REEVE_FAILED (-4)           /* the host answered with a failure */
#define REEVE_INTERNAL (-100)       /* the library itself failed */

/* The levels of `reeve_log`. */
#define REEVE_LOG_TRACE 0
#define REEVE_LOG_DEBUG 1
#define REEVE_LOG_INFO 2
#define REEVE_LOG_WARNING 3
#define REEVE_LOG_ERROR 4
#define REEVE_LOG_CRITICAL 5

/*
 * Whom a call to the host is made for: an instance of the plugin, the plugin type, or one run of a block.
 *
 * `create` gets one for the instance, which lives until `destroy` returns. It is for all that is not part of a call. Every
 * `call` gets one of its own, which lives until the reply is sent and carries that call: when the host gives the call up,
 * `reeve_cancelled` says so and the calls made through it are cancelled too. Calls through the one of `create` are not: they end
 * with their answer or their deadline. For an operation of an instance it acts for that
 * instance, except for REEVE_OP_ACTION_FLOW_SUBMIT: there it acts for the flow, and `connection.*` and `devices.feed.*` need the
 * one of `create`. The one of REEVE_OP_ALERT_SUBSCRIBE stands for the subscription: it lives on until REEVE_OP_ALERT_UNSUBSCRIBE of
 * it is answered or the subscribing failed. A later use returns REEVE_INVALID_STATE.
 */
typedef struct reeve_host reeve_host;

/*
 * An answer the host waits for. Send it exactly once, from any thread, with `reeve_reply_ok` or `reeve_reply_fail`; it is
 * gone afterwards. An answer that never comes ends with the deadline of the call.
 */
typedef struct reeve_reply reeve_reply;

/* The plugin. The struct and all it points to stay unchanged until `reeve_run` returns. */
typedef struct reeve_plugin {
  /* sizeof(reeve_plugin). Later versions add members at the end. */
  uint32_t struct_size;

  /* The id of the plugin, as in its manifest. */
  const char *plugin_type_id;

  /* The names of the operations that `call` answers, ended by NULL. They say what the plugin can do: a plugin that lists
   * REEVE_OP_INPUT_COMMAND takes commands. A name the library does not know ends `reeve_run` with an error. */
  const char *const *operations;

  /* A `NativePluginFacts` object, or NULL: fixed facts, such as the type of the discovery provider. */
  const char *facts_json;

  /* Handed back to `create` and `call`. */
  void *user;

  /* Makes an instance and stores it in `*instance`; anything but NULL is fine. `config_json` is an object with the values of
   * the configuration, all of them strings. Returns REEVE_OK or a negative status. Keep it short and reach for the device in
   * `start`, whose reply can say what went wrong. After a failure `host` is gone and `destroy` is not called. */
  int32_t (*create)(void *user, reeve_host *host, const char *config_json, void **instance);

  /* Start and stop the instance; the answer is `{}` or NULL. `stop` also ends the camera sessions and the connections of the
   * instance. After a `start` that failed `destroy` may come without `stop`. */
  void (*start)(void *instance, reeve_reply *reply);
  void (*stop)(void *instance, reeve_reply *reply);

  /* Frees the instance. No other callback of this struct runs for it any more, and none will. The `done` of `reeve_call_async` is
   * none of them: it can still come after this. */
  void (*destroy)(void *instance);

  /* Answers the operation `operation`. `instance` is NULL for an operation of the type: a block, a config flow, an alert
   * subscriber. Calls to an instance come from the return of `create` until `destroy`, also while `start` or `stop` runs and
   * after `stop` has replied. `host` is the one of this call; use it for all that belongs to the operation, and the one of `create` for what
   * goes on after the reply. */
  void (*call)(void *user, void *instance, reeve_host *host, const char *operation, const char *request_json,
               reeve_reply *reply);
} reeve_plugin;

/* Runs the plugin until the host ends it, then returns REEVE_OK. Pass on the arguments of `main`. */
int32_t reeve_run(const reeve_plugin *plugin, int argc, char **argv);

/* Asks the host and waits for the answer. `request_json` may be NULL for `{}`. `response_json` may be NULL; otherwise it gets
 * the answer, to be freed with `reeve_free`, or NULL after a failure. */
int32_t reeve_call(reeve_host *host, const char *operation, const char *request_json, char **response_json);

/* Takes the answer of `reeve_call_async`. One of the two texts is there and the other NULL; `error_json` is the object that
 * `reeve_last_error` describes. */
typedef void (*reeve_done)(void *state, int32_t status, const char *response_json, const char *error_json);

/* Asks the host without waiting. After REEVE_OK `done` is called exactly once, on a thread of the library and possibly before
 * this function returns. After a negative status it is never called. Through the `host` of `create` it can come after `destroy`:
 * keep what `state` points to until then. */
int32_t reeve_call_async(reeve_host *host, const char *operation, const char *request_json, reeve_done done, void *state);

/* Answers with a result. `response_json` may be NULL for `{}`. A second answer is ignored and logged once. */
void reeve_reply_ok(reeve_reply *reply, const char *response_json);

/* Answers with a failure. `code` is for programs, in capitals such as "NOT_SUPPORTED"; `message` is for people. Both may be
 * NULL. `details_json` is an object with more about it, or NULL; for REEVE_OP_BLOCK_EXECUTE it is a `BlockFailureDetails`.
 * An answer that is no valid text or JSON, here or in `reeve_reply_ok`, reaches the host as the failure INVALID_ARGUMENT or
 * INVALID_JSON. */
void reeve_reply_fail(reeve_reply *reply, const char *code, const char *message, const char *details_json);

/* Waits up to `wait_ms` milliseconds and returns 1 as soon as the work that `host` stands for is given up: for the one of a
 * `call` that this call was given up, for the one of `create` that the instance is being stopped, for the one of
 * REEVE_OP_ALERT_SUBSCRIBE that the subscription is being ended. Returns 0 when the time is over, a negative status on failure.
 * With 0 it only looks. */
int32_t reeve_cancelled(reeve_host *host, int32_t wait_ms);

/* Writes to the log of the host. `level` is one of the REEVE_LOG values. */
void reeve_log(reeve_host *host, int32_t level, const char *message);

/* Frees a text that the library gave. NULL is fine. */
void reeve_free(char *text);

/* Gives the last failure of a function on this thread as `{ "code": ..., "message": ..., "details": ... }`, to be freed with
 * `reeve_free`, or NULL when there was none. `details` is there for failures that have more to say. */
int32_t reeve_last_error(char **error_json);

/* The version of the SDK the library is from, such as "1.14.0". Do not free it. */
const char *reeve_sdk_version(void);

/* The names of the operations, generated from the list in Reeve.PluginNative. */
/* <operations> */

/* Asked of the plugin. */
#define REEVE_OP_HEALTH_GET "health.get"
#define REEVE_OP_MENU_GET "menu.get"
#define REEVE_OP_INPUT_COMMAND "input.command"
#define REEVE_OP_INPUT_COMMAND_RAW "input.command_raw"
#define REEVE_OP_INPUT_RESYNC "input.resync"
#define REEVE_OP_INPUT_REDESCRIBE "input.redescribe"
#define REEVE_OP_INPUT_DESCRIBE_REMOVAL "input.describe_removal"
#define REEVE_OP_INPUT_SOURCES_REMOVED "input.sources_removed"
#define REEVE_OP_BLOCK_EXECUTE "block.execute"
#define REEVE_OP_ALERT_SUBSCRIBE "alert.subscribe"
#define REEVE_OP_ALERT_DELIVER "alert.deliver"
#define REEVE_OP_ALERT_UNSUBSCRIBE "alert.unsubscribe"
#define REEVE_OP_CONFIG_FLOW_START "config_flow.start"
#define REEVE_OP_CONFIG_FLOW_SUBMIT "config_flow.submit"
#define REEVE_OP_CONFIG_FLOW_ENDED "config_flow.ended"
#define REEVE_OP_REPAIR_FLOW_START "repair_flow.start"
#define REEVE_OP_REPAIR_FLOW_SUBMIT "repair_flow.submit"
#define REEVE_OP_ACTION_FLOW_START "action_flow.start"
#define REEVE_OP_ACTION_FLOW_SUBMIT "action_flow.submit"
#define REEVE_OP_ACTION_FLOW_ENDED "action_flow.ended"
#define REEVE_OP_NOTIFICATION_SEND "notification.send"
#define REEVE_OP_NOTIFICATION_TEST "notification.test"
#define REEVE_OP_VIEW_BUILD "view.build"
#define REEVE_OP_DIAGNOSTICS_COLLECT "diagnostics.collect"
#define REEVE_OP_DIAGNOSTICS_VIEW "diagnostics.view"
#define REEVE_OP_DISCOVERY_SCAN "discovery.scan"
#define REEVE_OP_ONBOARDING_CONTEXT "onboarding.context"
#define REEVE_OP_ONBOARDING_COMPLETE "onboarding.complete"
#define REEVE_OP_HTTP_REQUEST "http.request"
#define REEVE_OP_CAMERA_MEDIA_ORIGIN "camera.media_origin"
#define REEVE_OP_CAMERA_PLANE_INGEST "camera.plane_ingest"
#define REEVE_OP_CAMERA_CAN_NEGOTIATE "camera.can_negotiate"
#define REEVE_OP_CAMERA_SESSION_OPEN "camera.session_open"
#define REEVE_OP_CAMERA_SESSION_SIGNAL "camera.session_signal"
#define REEVE_OP_CAMERA_SESSION_CLOSE "camera.session_close"
#define REEVE_OP_PEER_CALL "peer.call"
#define REEVE_OP_DRAIN_CAPTURE "drain.capture"
#define REEVE_OP_DRAIN_RESTORE "drain.restore"
#define REEVE_OP_FEED_EVENT "feed.event"
#define REEVE_OP_OAUTH_REFRESH_CONTEXT "oauth.refresh_context"
#define REEVE_OP_CONNECTION_LOST "connection.lost"

/* Asked of the host. */
#define REEVE_OP_HOST_INFO "host.info"
#define REEVE_OP_DEVICE_DISCOVERED "device.discovered"
#define REEVE_OP_DEVICE_REMOVED "device.removed"
#define REEVE_OP_DEVICE_STATE "device.state"
#define REEVE_OP_DEVICE_CAPABILITIES "device.capabilities"
#define REEVE_OP_DEVICE_AVAILABILITY "device.availability"
#define REEVE_OP_DEVICE_EVENT "device.event"
#define REEVE_OP_HEALTH_REPORT "health.report"
#define REEVE_OP_DEVICES_LIST "devices.list"
#define REEVE_OP_DEVICES_GET "devices.get"
#define REEVE_OP_DEVICES_LIST_FOR_USER "devices.list_for_user"
#define REEVE_OP_DEVICES_GET_FOR_USER "devices.get_for_user"
#define REEVE_OP_DEVICES_COMMAND "devices.command"
#define REEVE_OP_DEVICES_COMMAND_FOR_USER "devices.command_for_user"
#define REEVE_OP_DEVICES_RAW_PROPERTIES "devices.raw_properties"
#define REEVE_OP_DEVICES_CONTRIBUTE_EVENT "devices.contribute_event"
#define REEVE_OP_DEVICES_METADATA_GET "devices.metadata.get"
#define REEVE_OP_DEVICES_METADATA_SET "devices.metadata.set"
#define REEVE_OP_DEVICES_METADATA_DELETE "devices.metadata.delete"
#define REEVE_OP_DEVICES_METADATA_ALL "devices.metadata.all"
#define REEVE_OP_DEVICES_FEED_SUBSCRIBE "devices.feed.subscribe"
#define REEVE_OP_DEVICES_FEED_UNSUBSCRIBE "devices.feed.unsubscribe"
#define REEVE_OP_SETTINGS_CONFIG_GET "settings.config.get"
#define REEVE_OP_SETTINGS_CONFIG_SAVE "settings.config.save"
#define REEVE_OP_SETTINGS_CONFIG_DELETE "settings.config.delete"
#define REEVE_OP_SETTINGS_VALUE_GET "settings.value.get"
#define REEVE_OP_SETTINGS_VALUE_SAVE "settings.value.save"
#define REEVE_OP_CACHE_GET "cache.get"
#define REEVE_OP_CACHE_GET_DELETE "cache.get_delete"
#define REEVE_OP_CACHE_SET "cache.set"
#define REEVE_OP_CACHE_TRY_SET "cache.try_set"
#define REEVE_OP_CACHE_REMOVE "cache.remove"
#define REEVE_OP_STORAGE_EXISTS "storage.exists"
#define REEVE_OP_STORAGE_METADATA "storage.metadata"
#define REEVE_OP_STORAGE_DELETE "storage.delete"
#define REEVE_OP_STORAGE_LIMITS "storage.limits"
#define REEVE_OP_STORAGE_PUT "storage.put"
#define REEVE_OP_STORAGE_READ_OPEN "storage.read.open"
#define REEVE_OP_STORAGE_READ_NEXT "storage.read.next"
#define REEVE_OP_STORAGE_WRITE_OPEN "storage.write.open"
#define REEVE_OP_STORAGE_WRITE_CHUNK "storage.write.chunk"
#define REEVE_OP_STORAGE_WRITE_COMMIT "storage.write.commit"
#define REEVE_OP_STORAGE_LIST_OPEN "storage.list.open"
#define REEVE_OP_STORAGE_LIST_NEXT "storage.list.next"
#define REEVE_OP_STORAGE_CLOSE "storage.close"
#define REEVE_OP_DATA_PROTECT "data.protect"
#define REEVE_OP_DATA_UNPROTECT "data.unprotect"
#define REEVE_OP_SCENES_LIST "scenes.list"
#define REEVE_OP_SCENES_ACTIVATE "scenes.activate"
#define REEVE_OP_PUSH_LIST "push.list"
#define REEVE_OP_PUSH_DELETE "push.delete"
#define REEVE_OP_OAUTH_TOKENS "oauth.tokens"
#define REEVE_OP_PEERS_LIST "peers.list"
#define REEVE_OP_PEERS_INVOKE "peers.invoke"
#define REEVE_OP_NOTIFY_OUTPUTS "notify.outputs"
#define REEVE_OP_NOTIFY_SEND "notify.send"
#define REEVE_OP_NOTIFY_TEST "notify.test"
#define REEVE_OP_ISSUE_RAISE "issue.raise"
#define REEVE_OP_ISSUE_CLEAR "issue.clear"
#define REEVE_OP_AUDIT_WRITE "audit.write"
#define REEVE_OP_CONNECTION_ACQUIRE "connection.acquire"
#define REEVE_OP_CONNECTION_IS_OWNED "connection.is_owned"
#define REEVE_OP_CONNECTION_RELEASE "connection.release"
#define REEVE_OP_CONNECTION_COMMAND "connection.command"
#define REEVE_OP_CONNECTION_RESYNC "connection.resync"
#define REEVE_OP_CAMERA_SIGNAL "camera.signal"
#define REEVE_OP_METRICS_REPORT "metrics.report"
#define REEVE_OP_EGRESS_PROXY "egress.proxy"
#define REEVE_OP_TLS_TRUST "tls.trust"
#define REEVE_OP_TLS_ACCEPTED "tls.accepted"
#define REEVE_OP_TLS_REJECTED "tls.rejected"
#define REEVE_OP_SCRIPT_DEVICES_CONTROL "script.devices.control"
#define REEVE_OP_SCRIPT_DEVICES_RAW_PROPERTIES "script.devices.raw_properties"
#define REEVE_OP_SCRIPT_DEVICES_GET "script.devices.get"
#define REEVE_OP_SCRIPT_DEVICES_LIST "script.devices.list"
#define REEVE_OP_SCRIPT_DEVICES_MANY "script.devices.many"
#define REEVE_OP_SCRIPT_DEVICES_HISTORY "script.devices.history"
#define REEVE_OP_SCRIPT_SCENES_ACTIVATE "script.scenes.activate"
#define REEVE_OP_SCRIPT_SCENES_LIST "script.scenes.list"
#define REEVE_OP_SCRIPT_SCENES_GET "script.scenes.get"
#define REEVE_OP_SCRIPT_WORKFLOWS_LIST "script.workflows.list"
#define REEVE_OP_SCRIPT_WORKFLOWS_GET "script.workflows.get"
#define REEVE_OP_SCRIPT_WORKFLOWS_TRIGGER "script.workflows.trigger"
#define REEVE_OP_SCRIPT_HELPERS_GET "script.helpers.get"
#define REEVE_OP_SCRIPT_HELPERS_LIST "script.helpers.list"
#define REEVE_OP_SCRIPT_HELPERS_SET "script.helpers.set"
#define REEVE_OP_SCRIPT_HELPERS_INCREMENT "script.helpers.increment"
#define REEVE_OP_SCRIPT_ROOMS "script.rooms"
#define REEVE_OP_SCRIPT_HOME "script.home"
#define REEVE_OP_SCRIPT_NOTIFY "script.notify"
#define REEVE_OP_SCRIPT_CLOCK "script.clock"
#define REEVE_OP_SCRIPT_HTTP_CHECK "script.http_check"
#define REEVE_OP_BLOCK_SECRET "block.secret"

/* </operations> */

#ifdef __cplusplus
}
#endif

#endif
