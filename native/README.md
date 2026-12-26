# Native plugins

A native plugin is a Linux program that adds devices, workflow blocks or other parts to Reeve. You write it in C, C++, Rust
or any other language that can call C functions. For Python there is
[a package](https://github.com/reeve-iot/reeve-sdk/tree/main/languages/python) that does this for you. This folder has all it
needs:

| File | What it is |
|---|---|
| [`include/reeve.h`](include/reeve.h) | The interface: the functions of the library, the callbacks of a plugin and the names of the operations |
| [`operations.json`](operations.json) | Every operation with a JSON schema of its request and its answer, for people and for code generators |
| [`devices.md`](devices.md) | The types of devices, and the keys and values of the commands they get |
| [`example/plugin.c`](example/plugin.c) | A complete plugin in C |
| [`stub/reeve.c`](stub/reeve.c), [`build-stub.sh`](build-stub.sh) | The library to link against, as source |

`reeve.h` is binding. This page explains it.

## How it works

Your program fills in a `reeve_plugin` struct and hands it to `reeve_run` in its `main`. The host starts the program and
`reeve_run` talks to the host until the host ends the plugin.

The functions are in the library `libreeve.so.1`. The host puts it beside your program, so you never ship it.

Beyond starting and stopping there is one mechanism, the operation. An operation has a name, a request and an answer. The
request and the answer are JSON objects.

- The host asks your plugin through the callback `call`, for example `input.command` to switch a lamp.
- Your plugin asks the host with `reeve_call` or `reeve_call_async`, for example `device.state` to report that the lamp is
  on.

The tables [at the end](#operations-of-the-plugin) list all operations.

## Compile and link

A program links against a stub of the library, `build/linux-x64/libreeve.so.1` or `build/linux-arm64/libreeve.so.1`. The
stub has the names of the functions and no code: the program runs with the library of the host.

The archive `reeve-native-<version>.tar.gz` of a
[release](https://github.com/reeve-iot/reeve-sdk/releases) is this folder with both stubs ready in `build`. In the
repository build them once. This needs `clang` and `lld`:

```bash
./build-stub.sh build
```

Then compile the program and link the stub for your platform. In this folder, for the example:

```bash
cc -std=c11 -Wall -Wextra -I include -o build/acme-thermometer example/plugin.c -L build/linux-x64 -l:libreeve.so.1
```

Write `-l:libreeve.so.1`, with the colon: the file has no `libreeve.so` beside it. The program must be linked dynamically
against glibc. The host runs plugins on `linux-x64` and `linux-arm64`.

The host has glibc 2.43, the version of Ubuntu 26.04. A program runs on the glibc version it was built against and on newer
ones, so build on a system with glibc 2.43 or older. `reeve-plugindev` and the host refuse a program, or a library beside
it, that needs a newer one. `readelf -V <program>` lists the versions it needs as `GLIBC_<version>`.

A plugin in C++ carries the C++ library in the program: link it with `-static-libstdc++ -static-libgcc`. Otherwise it can
need a newer `libstdc++` than the host has, which `reeve-plugindev` does not check. The
[sample in C++](https://github.com/reeve-iot/reeve-sdk/tree/main/samples/native-cpp) is a complete plugin with its build and
its tests.

[The guide of `reeve-plugindev`](https://github.com/reeve-iot/reeve-sdk/blob/main/docs/plugin-dev-cli.md#pack-for-a-native-plugin)
describes the manifest and how to pack the program.

## A complete example

This plugin reports the temperature of the processor. It compiles as C11 and as C++17.

<!-- <example> -->

```c
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "reeve.h"

typedef struct thermometer {
  reeve_host *host;
} thermometer;

static int32_t create(void *user, reeve_host *host, const char *config_json, void **instance) {
  (void)user;
  (void)config_json;
  thermometer *self = (thermometer *)malloc(sizeof(thermometer));
  if (self == NULL) {
    return REEVE_FAILED;
  }

  self->host = host;
  *instance = self;
  return REEVE_OK;
}

static void destroy(void *instance) {
  free(instance);
}

static int read_temperature(double *celsius) {
  long millidegrees;
  FILE *file = fopen("/sys/class/thermal/thermal_zone0/temp", "r");
  if (file == NULL) {
    return 0;
  }

  int found = fscanf(file, "%ld", &millidegrees) == 1;
  fclose(file);
  if (found) {
    *celsius = (double)millidegrees / 1000.0;
  }

  return found;
}

static int32_t report(reeve_host *host) {
  int32_t status = reeve_call(host, REEVE_OP_DEVICE_DISCOVERED,
                              "{\"device\":{\"deviceKind\":\"sensor\",\"sourceId\":\"cpu\",\"friendlyName\":\"Processor\","
                              "\"temperature\":{\"stateKey\":\"temperature\",\"displayName\":\"Temperature\","
                              "\"isControllable\":false,\"unit\":\"°C\"}}}",
                              NULL);
  if (status != REEVE_OK) {
    return status;
  }

  double celsius;
  if (!read_temperature(&celsius)) {
    return reeve_call(host, REEVE_OP_DEVICE_AVAILABILITY, "{\"sourceId\":\"cpu\",\"online\":false}", NULL);
  }

  char state[256];
  snprintf(state, sizeof state,
           "{\"sourceId\":\"cpu\",\"state\":{\"type\":\"Sensor\",\"sourceId\":\"cpu\",\"friendlyName\":\"Processor\","
           "\"online\":true,\"temperature\":%.1f}}",
           celsius);
  return reeve_call(host, REEVE_OP_DEVICE_STATE, state, NULL);
}

static void report_and_reply(reeve_host *host, reeve_reply *reply) {
  if (report(host) == REEVE_OK) {
    reeve_reply_ok(reply, NULL);
    return;
  }

  char *error = NULL;
  reeve_last_error(&error);
  reeve_reply_fail(reply, "FAILED", "The temperature was not reported.", error);
  reeve_free(error);
}

static void start(void *instance, reeve_reply *reply) {
  report_and_reply(((thermometer *)instance)->host, reply);
}

static void stop(void *instance, reeve_reply *reply) {
  (void)instance;
  reeve_reply_ok(reply, NULL);
}

static void call(void *user, void *instance, reeve_host *host, const char *operation, const char *request_json,
                 reeve_reply *reply) {
  (void)user;
  (void)instance;
  (void)request_json;
  if (strcmp(operation, REEVE_OP_HEALTH_GET) == 0) {
    reeve_reply_ok(reply, "{\"status\":\"Healthy\"}");
  } else if (strcmp(operation, REEVE_OP_INPUT_RESYNC) == 0) {
    report_and_reply(host, reply);
  } else {
    reeve_reply_fail(reply, "NOT_SUPPORTED", operation, NULL);
  }
}

int main(int argc, char **argv) {
  static const char *const operations[] = {REEVE_OP_HEALTH_GET, REEVE_OP_INPUT_RESYNC, NULL};
  reeve_plugin plugin;
  memset(&plugin, 0, sizeof plugin);
  plugin.struct_size = sizeof plugin;
  plugin.plugin_type_id = "acme-thermometer";
  plugin.operations = operations;
  plugin.create = create;
  plugin.start = start;
  plugin.stop = stop;
  plugin.destroy = destroy;
  plugin.call = call;
  return reeve_run(&plugin, argc, argv) == REEVE_OK ? EXIT_SUCCESS : EXIT_FAILURE;
}
```

<!-- </example> -->

It reports when it starts and when the host asks with `input.resync`. A plugin that measures all the time starts a thread
in `start`, which reports in a loop such as `while (reeve_cancelled(host, 60000) == 0)`, and waits for the thread in `stop`.

## The life of an instance

A person can set up a plugin several times, for example once per gateway. Each of these is an instance.

1. `create` makes the instance and stores it in `*instance`. It gets the configuration as a JSON object whose values are all
   strings. Keep it short and do not reach for the device here. After a failure `host` is
   gone and `destroy` is not called.
2. `start` connects to the device. Its reply can say what went wrong.
3. `call` answers operations.
4. `stop` ends the work of the instance, with its camera sessions and its connections.
5. `destroy` frees it. No other callback runs for it any more. Only the `done` of a `reeve_call_async` can still come: free what
   it needs in `done`, not in `destroy`.

Calls are not limited to the time between `start` and `stop`. They can come as soon as `create` has returned, while `start` or
`stop` runs, and after `stop` has replied. Free what they use in `destroy`, or make them check whether it is still there.

After a `start` that failed, `destroy` may come without `stop`.

## Calls without an instance

Some operations belong to the plugin and not to an instance: a workflow block (`block.execute`), a config flow
(`config_flow.*`), an alert subscriber (`alert.*`) and a repair flow without an instance. For them `instance` is `NULL`.

## Which `reeve_host` to use

A `reeve_host` says for whom you ask the host. You get one in two places:

| From | Use it for | Lives until | `reeve_cancelled` says |
|---|---|---|---|
| `create` | work of the instance that is not part of a call, such as a loop that reads the device | `destroy` returns | that the instance is being stopped |
| `call` | everything that belongs to this one operation | its reply is sent | that the host gave this call up |

What you ask through the `host` of a call is part of that call and is cancelled with it. For what goes on after the reply, use
the one of `create`. What you ask through that one is not cancelled, not even while the instance is being stopped. An alert subscriber has none, so the `host` of `alert.subscribe` stays usable until its
`alert.unsubscribe` is answered. For it `reeve_cancelled` says that the subscription is being ended.

There are three kinds of `reeve_host`:

| Kind | Stands for |
|---|---|
| instance | an instance of the plugin: the one of `create`, and the one of each call to the instance |
| type | the plugin without an instance |
| run | one run of a workflow block |

The tables below say which kinds an operation goes with. With another kind it fails with `WRONG_SCOPE`. The operations
`script.*` and `block.secret` are for blocks only. `script.*` works with the rights of the person who owns the workflow.

`host.info` says which kind a `reeve_host` is, which permissions the plugin was given and which services exist for it:

<!-- <services> -->

| Service | Operations |
| --- | --- |
| `devices.read` | `devices.list`, `devices.get`, the metadata and the feeds. |
| `devices.control` | `devices.command` and `devices.raw_properties`. |
| `devices.events` | `devices.contribute_event`. |
| `scenes` | `scenes.*`. |
| `settings` | `settings.*`. |
| `oauth.tokens` | `oauth.tokens`. |
| `cache` | `cache.*`. |
| `storage` | `storage.*`. |
| `push.devices` | `push.*`. |
| `peers` | `peers.*`. |
| `http.egress` | `egress.proxy`. |
| `tls.trust` | `tls.*`. |
| `connection.ownership` | `connection.*`. |
| `script` | `script.*`. |

<!-- </services> -->

## Rules

**Text.** Text is UTF-8 and ends with a zero byte. JSON members are written in camel case and enums by name. You may leave
out a member that is `null`. Ignore members you do not know. Bytes are base64. A time is RFC 3339 and says its offset, such as
`2026-01-31T12:00:00Z`; without one it is refused.

**Memory.**

- What you pass to a function is read before the function returns. You can free it right after.
- What a callback gets is valid until the callback returns. Copy what you need longer.
- Text that the library gives you is yours. Free it with `reeve_free`. The text of `reeve_sdk_version` is the exception: do
  not free it.
- The `reeve_plugin` struct and all it points to stay unchanged until `reeve_run` returns.

**Threads.** Callbacks come on threads of the library, several at once. Each has a thread of its own, so it may block.
Protect what they share. You may call every function from any thread.

**Replies.** Answer every `reeve_reply` exactly once, with `reeve_reply_ok` or `reeve_reply_fail`. You may do it later and
from another thread. A second answer is ignored. An answer that never comes ends with the deadline of the call.

**Deadlines.** An operation usually has 30 seconds, `drain.capture` has 5 and `health.get` has 2. `stop` has 25 seconds, and only a
few when all of Reeve is shutting down. `health.get` and `menu.get` are asked again and again: answer them from memory and do not
ask the device.

**Exceptions.** No exception and no panic may leave a callback. Catch it and answer with `reeve_reply_fail`.

**Cancellation.** `reeve_cancelled(host, wait_ms)` returns 1 when the work that `host` stands for is given up: this
one call for the `host` of `call`, the whole instance for the `host` of `create`. It waits up to `wait_ms` milliseconds for
that. Use it in the place of a sleep, and ask with 0 between the steps of long work.

**The life of `reeve_host`.** Do not use a `reeve_host` after its end, see the table above. A function that gets one then
returns `REEVE_INVALID_STATE`.

## What the plugin says about itself

`operations` lists the names of the operations that `call` answers. The host reads from it what the plugin can do: a plugin
that lists `input.command` takes commands. Name only what you answer. A name that the library does not know ends
`reeve_run` with an error.

Some operations belong together. Answer all of a group or none, otherwise `reeve_run` ends with an error:

- `camera.session_open`, `camera.session_signal`, `camera.session_close`
- `drain.capture`, `drain.restore`
- `notification.send`, `notification.test`
- `onboarding.context`, `onboarding.complete`

Others need something beside them, or `reeve_run` ends with an error as well:

| With | goes |
|---|---|
| `action_flow.start` | `action_flow.submit` and `menu.get` |
| `repair_flow.start` | `repair_flow.submit` and the fact `repairFlowIds` |
| `discovery.scan` | the fact `discoveryProviderType` |
| `onboarding.context` | the facts `onboardingKind` and `onboardingDisplayName` |
| workflow blocks in the manifest | `block.execute` |
| alert subscribers in the manifest | `alert.subscribe`, `alert.deliver` and `alert.unsubscribe` |
| a config flow in the manifest | `config_flow.start` and `config_flow.submit` |

A plugin that calls `devices.feed.subscribe` answers `feed.event`.

`facts_json` holds the few facts that are not operations. It is a `NativePluginFacts` object, and `NULL` when you need none
of them:

| Member | For |
|---|---|
| `discoveryProviderType` | a plugin that answers `discovery.scan`: the type of the discovery provider |
| `onboardingKind`, `onboardingDisplayName` | a plugin that answers `onboarding.context`: the kind of onboarding and the name that people see |
| `isOutput` | an output that does not answer `notification.send`; a plugin that answers it always is one |
| `exposesPeerCalls` | a plugin that answers `peer.call` and does not want other plugins to call it: `false` |
| `repairFlowIds` | a plugin that answers `repair_flow.start`: the ids of its repair flows; the host refuses any other id |

## Errors

A function returns `REEVE_OK` or a negative status. After a negative status `reeve_last_error` gives the failure. Ask on the
same thread. `reeve_call_async` hands the same object to `done`:

```json
{
  "code": "PERMISSION_DENIED",
  "message": "The plugin may not control devices.",
  "details": { "permission": "devices.control" }
}
```

`code` is for programs, `message` is for people. `details` is there when there is more to say.

Your plugin fails an operation with `reeve_reply_fail`. Use a code from the table, such as `NOT_SUPPORTED`, or one of your
own in capitals.

These are the codes of the library and the host. Where a code has details, the table names their record, and `errorDetails`
in `operations.json` has its schema:

<!-- <error-codes> -->

| Code | When |
| --- | --- |
| `INVALID_ARGUMENT` | A pointer is NULL, a text is not UTF-8, a number is out of range, or the host refuses a value of the request. |
| `INVALID_JSON` | A text is not JSON or lacks a required member. |
| `INVALID_STATE` | The `reeve_host` is no longer alive, or the plugin already runs. |
| `INVALID_OPERATION` | The host cannot do it as things are, for example because the device, scene or workflow does not exist or the device is offline. |
| `INTERNAL` | The library itself failed. |
| `OPERATION_UNKNOWN` | The library does not know the operation. |
| `WRONG_SCOPE` | The operation does not go with this kind of `reeve_host`. |
| `CANCELLED` | The caller gave up, or the call that the `reeve_host` belongs to was given up. |
| `TIMEOUT` | No answer came in time. |
| `NOT_SUPPORTED` | The operation is not supported here. A plugin uses it too, for example for a command it does not know. |
| `FAILED` | The operation failed for a reason of its own. |
| `PERMISSION_DENIED` | The plugin was not given the permission; `PermissionDeniedDetails`. |
| `SERVICE_UNAVAILABLE` | The service does not exist for the caller; `host.info` lists those that do. |
| `LIMIT_REACHED` | A limit of the host was reached; `LimitReachedDetails`. |
| `CRYPTOGRAPHY_FAILED` | `data.unprotect` got bytes that `data.protect` of the same instance did not make. |
| `STORAGE_MIGRATING` | The object storage is being moved; try again later. |
| `STORAGE_HANDLE_CLOSED` | The host closed the handle of a read, write or list, for example because it was unused for two minutes; do the transfer again. |
| `STORAGE_UNAVAILABLE` | The object storage does not answer. |
| `PEER_NOT_AVAILABLE` | No running instance of the other plugin takes calls. |
| `PEER_AMBIGUOUS` | Several instances of the other plugin take calls and the request names none; `PeerAmbiguousDetails`. |
| `PEER_FAILED` | The other plugin answered with a failure. |
| `CONNECTION_UNAVAILABLE` | No replica ran the call for the connection; it is safe to retry. `ConnectionUnavailableDetails`. |
| `CONNECTION_UNCONFIRMED` | The replica that holds the connection did not answer; the call may have run. |
| `CONNECTION_FAILED` | The replica that holds the connection answered with a failure; `ConnectionFailedDetails`. |
| `WORKFLOW_REFUSED` | The workflow was not started; `WorkflowRefusedDetails`. |
| `WORKFLOW_PARKED` | The workflow waits for something and goes on by itself, so it gives no outputs; `WorkflowParkedDetails`. |

<!-- </error-codes> -->

The details of a failed `block.execute` are a `BlockFailureDetails`, whatever the code. Those of a failed `block.secret` are one when
the workflow gave a code; the failure is `FAILED` then. A block sets
`kind` to `Coded` and gives a `workflowCode` to let the workflow handle the failure. Leave `output` out then: it says that the
value of this output cannot be written as JSON, and the workflow gets the code for that and not yours.

## Requests to the outside

Your plugin brings its own HTTP client. Three things make it fit into the home:

- **The proxy.** `egress.proxy` gives the SOCKS5 proxy that connections to the outside go through, with its user name and
  password, the time to wait for a connection and the largest answer to read into memory. Let the proxy resolve the names
  (`socks5h` in curl), because the permission is by name. Its answer 2 means that the plugin was not given the host. Ask
  again when a connection to the proxy fails, since its address can change.
- **Certificates.** `tls.trust` gives the certificate authorities that the home trusts besides the public ones, as PEM. Add
  them to those of your TLS library. When you refuse the certificate of a server, report it with `tls.rejected`, so that the
  operator can trust it. When you accept one, report it with `tls.accepted`.
- **Addresses in a block.** A workflow block asks `script.http_check` whether it may call an address before it does.

## Values and schemas

`operations.json` lists the values that an enum has in this version, and in `tokens` the words that states and events use, such as
`button.singleClick` for an event. Both grow. When you generate code from the schemas, make it take a value and a kind that it does
not know, and `null` for a member that is not required.

The values of an `input.command` have keys such as `light.brightness`. [`devices.md`](devices.md) lists them for every type of device.

## What a native plugin cannot do

It cannot deploy containers beside it: the workloads of a .NET plugin have no operations here.

## Versions

- New operations, and new members that may be left out, are added at any time. The column *Since* names the SDK version that
  brought an operation. Set `minSdkVersion` in the manifest to the newest one you need.
- Enums such as `DeviceType` and `CapabilityKind` get new values at any time, and records that are told apart by a member get
  new kinds: the state of a device by `type`, a discovered device by `deviceKind`. Your plugin must take a value it does not
  know without failing on the whole text, for example by leaving that device out. The other way round the host refuses a
  value it does not know with `INVALID_JSON`, so `minSdkVersion` counts for the values you send too.
- An operation never changes its meaning. A changed meaning is a new operation with a new name.
- The C interface grows by members at the end of `reeve_plugin` and by new functions. Set `struct_size` to
  `sizeof(reeve_plugin)`, so that the library knows which members you have.
- Any other change gives the library a new name, `libreeve.so.2`, and raises `REEVE_ABI`.
- An operation the host does not know fails with `OPERATION_UNKNOWN`. A plugin that can do without a newer operation tries it
  and goes on after this code.

## Operations of the plugin

The host asks, the plugin answers in `call`. The records are in `$defs` of `operations.json`.

<!-- <plugin-operations> -->

| Operation | `reeve_host` | Request | Answer | Since | What it does |
| --- | --- | --- | --- | --- | --- |
| `health.get` | instance | `{}` | `HealthReport` | 1.14.0 | Says how the instance is doing. |
| `menu.get` | instance | `{}` | `MenuGetResponse` | 1.14.0 | Lists the views, menu entries and actions of the instance. |
| `input.command` | instance | `InputCommandRequest` | `{}` | 1.14.0 | Sends a typed command to a device. |
| `input.command_raw` | instance | `InputCommandRawRequest` | `{}` | 1.14.0 | Sends a command in the vendor's own words to a device. |
| `input.resync` | instance | `{}` | `{}` | 1.14.0 | Asks the instance to report all its devices and states again. |
| `input.redescribe` | instance | `InputRedescribeRequest` | `InputRedescribeResponse` | 1.14.0 | Asks for a fresh description of one device. |
| `input.describe_removal` | instance | `InputDescribeRemovalRequest` | `InputDescribeRemovalResponse` | 1.14.0 | Says in one sentence what happens on the vendor's side when a device is removed. |
| `input.sources_removed` | instance | `InputSourcesRemovedRequest` | `{}` | 1.14.0 | Tells the instance that devices were removed from the home. |
| `block.execute` | run | `BlockExecuteRequest` | `BlockExecuteResponse` | 1.14.0 | Runs a workflow block. |
| `alert.subscribe` | type | `AlertSubscribeRequest` | `{}` | 1.14.0 | Starts an alert subscriber. |
| `alert.deliver` | type | `AlertDeliverRequest` | `{}` | 1.14.0 | Hands an alert to a subscriber. |
| `alert.unsubscribe` | type | `AlertUnsubscribeRequest` | `{}` | 1.14.0 | Ends an alert subscriber. |
| `config_flow.start` | type | `{}` | `ConfigFlowStep` | 1.14.0 | Gives the first step of the config flow. Its host can only write to the log; ask it while a step is answered. |
| `config_flow.submit` | type | `ConfigFlowSubmitRequest` | `FlowSubmitResponse` | 1.14.0 | Takes the answers to a step of the config flow. |
| `config_flow.ended` | type | `ConfigFlowEndedRequest` | `{}` | 1.14.0 | Tells that a config flow ended without a result. Its host can only write to the log. |
| `repair_flow.start` | instance, type | `RepairFlowStartRequest` | `ConfigFlowStep` | 1.14.0 | Gives the first step of a repair flow. Without a running instance its host can only write to the log. |
| `repair_flow.submit` | instance, type | `RepairFlowSubmitRequest` | `FlowSubmitResponse` | 1.14.0 | Takes the answers to a step of a repair flow. |
| `action_flow.start` | instance | `ActionFlowStartRequest` | `ConfigFlowStep` | 1.14.0 | Gives the first step of an action of the instance. |
| `action_flow.submit` | instance | `ActionFlowSubmitRequest` | `FlowSubmitResponse` | 1.14.0 | Takes the answers to a step of an action. Its host acts for the flow: connection.* and devices.feed.* need the host of create. |
| `action_flow.ended` | instance | `ActionFlowEndedRequest` | `{}` | 1.14.0 | Tells that an action ended without a result. |
| `notification.send` | instance | `NotificationRequest` | `{}` | 1.14.0 | Sends a notification to people. Fails when a channel did not take it or none applied; the host then sends it again, for up to 24 hours. |
| `notification.test` | instance | `NotificationRequest` | `NotificationTestResponse` | 1.14.0 | Sends a test notification and says how each channel did; a channel that failed is no failure of the operation. |
| `view.build` | instance | `ViewBuildRequest` | `ViewBuildResponse` | 1.14.0 | Builds the content of a view in the panel. |
| `diagnostics.collect` | instance | `{}` | `DiagnosticsCollectResponse` | 1.14.0 | Collects values for a diagnostics download. |
| `diagnostics.view` | instance | `{}` | `DiagnosticsViewResponse` | 1.14.0 | Builds the diagnostics view in the panel. |
| `discovery.scan` | instance | `{}` | `DiscoveryScanResponse` | 1.14.0 | Looks for devices that could be added. |
| `onboarding.context` | instance | `{}` | `OnboardingContext` | 1.14.0 | Gives what an app needs to bring a new device into the network. |
| `onboarding.complete` | instance | `OnboardingCompleteRequest` | `CommissionResult` | 1.14.0 | Takes over a device that an app brought into the network. |
| `http.request` | instance | `HttpEndpointRequest` | `HttpEndpointResponse` | 1.14.0 | Answers an HTTP request to the plugin's endpoint. |
| `camera.media_origin` | instance | `CameraSourceRequest` | `CameraMediaOriginResponse` | 1.14.0 | Says where the host reads a camera's pictures and streams. |
| `camera.plane_ingest` | instance | `CameraSourceRequest` | `CameraPlaneIngestResponse` | 1.14.0 | Says how the media plane takes a camera's stream in. |
| `camera.can_negotiate` | instance | `CameraSourceRequest` | `CameraCanNegotiateResponse` | 1.14.0 | Says whether a camera takes WebRTC sessions now; a plugin that does not answer it says yes. |
| `camera.session_open` | instance | `CameraSessionOpenRequest` | `CameraSessionOpenResponse` | 1.14.0 | Opens a WebRTC session with a camera. |
| `camera.session_signal` | instance | `CameraSignalRequest` | `{}` | 1.14.0 | Hands a signal of the viewer to a session; a failure ends the session. |
| `camera.session_close` | instance | `CameraSessionCloseRequest` | `{}` | 1.14.0 | Closes a WebRTC session. |
| `peer.call` | instance | `PeerCallRequest` | `PeerResponse` | 1.14.0 | Answers a call of another plugin. |
| `drain.capture` | instance | `{}` | `DrainCaptureResponse` | 1.14.0 | Gives the state that the next process of the instance takes over. Comes just before stop and has 5 seconds. |
| `drain.restore` | instance | `DrainRestoreRequest` | `{}` | 1.14.0 | Takes over the state of the previous process of the instance, after start has succeeded. An older version of the plugin may have written it. |
| `feed.event` | instance | `FeedEventRequest` | `{}` | 1.14.0 | Hands over a device state of a feed the instance subscribed to. |
| `oauth.refresh_context` | instance | `{}` | `OAuthRefreshContextResponse` | 1.14.0 | Gives what the host needs to refresh the instance's OAuth tokens. |
| `connection.lost` | instance | `ConnectionResourceRequest` | `{}` | 1.14.0 | Tells that the instance no longer holds a connection, so that it closes it. Neither its own connection.release nor its stop causes this. |

<!-- </plugin-operations> -->

## Operations of the host

The plugin asks with `reeve_call` or `reeve_call_async`, the host answers.

<!-- <host-operations> -->

| Operation | `reeve_host` | Request | Answer | Since | What it does |
| --- | --- | --- | --- | --- | --- |
| `host.info` | any | `{}` | `HostInfo` | 1.14.0 | Says who the caller is and what it may use. |
| `device.discovered` | instance, type | `DeviceDiscoveredRequest` | `{}` | 1.14.0 | Reports a device with everything it can do; of the type only a repair flow can. |
| `device.removed` | instance, type | `DeviceRemovedRequest` | `{}` | 1.14.0 | Reports that a device is gone for good; of the type only a repair flow can. |
| `device.state` | instance, type | `DeviceStateRequest` | `{}` | 1.14.0 | Reports the state of a device; of the type only a repair flow can. |
| `device.capabilities` | instance, type | `DeviceCapabilitiesRequest` | `{}` | 1.14.0 | Reports what a device can do now, when that changed; of the type only a repair flow can. |
| `device.availability` | instance, type | `DeviceAvailabilityRequest` | `{}` | 1.14.0 | Reports whether a device is reachable; of the type only a repair flow can. |
| `device.event` | instance, type | `DeviceEventRequest` | `{}` | 1.14.0 | Reports a momentary event, such as a pressed button; of the type only a repair flow can. |
| `health.report` | instance | `HealthReport` | `{}` | 1.14.0 | Reports how the instance is doing, as soon as that changes. Fails with INVALID_OPERATION when the plugin answers health.get: it is asked then. |
| `devices.list` | any | `{}` | `DeviceListResponse` | 1.14.0 | Lists the devices the plugin may see. |
| `devices.get` | any | `DeviceIdRequest` | `DeviceGetResponse` | 1.14.0 | Gives one device in detail. |
| `devices.list_for_user` | any | `UserIdRequest` | `DeviceListResponse` | 1.14.0 | Lists the devices a user may see. |
| `devices.get_for_user` | any | `DevicesGetForUserRequest` | `DeviceDetailsResponse` | 1.14.0 | Gives several devices in detail, those the user may see. |
| `devices.command` | any | `DeviceCommandRequest` | `DeviceCommandResult` | 1.14.0 | Sends a command to a device. |
| `devices.command_for_user` | any | `DeviceCommandForUserRequest` | `DeviceCommandResult` | 1.14.0 | Sends a command to a device with the rights of a user. |
| `devices.raw_properties` | any | `DeviceRawPropertiesRequest` | `DeviceCommandResult` | 1.14.0 | Writes vendor properties of a device. |
| `devices.contribute_event` | instance | `DeviceContributeEventRequest` | `DeviceContributeEventResponse` | 1.14.0 | Adds an event to a device of another plugin. |
| `devices.metadata.get` | any | `DeviceIdRequest` | `DeviceMetadataResponse` | 1.14.0 | Reads the metadata of a device. |
| `devices.metadata.set` | instance, type | `DeviceMetadataSetRequest` | `{}` | 1.14.0 | Replaces the metadata of a device of this instance; of the type only a repair flow can. |
| `devices.metadata.delete` | instance, type | `DeviceIdRequest` | `{}` | 1.14.0 | Clears the metadata of a device of this instance; of the type only a repair flow can. |
| `devices.metadata.all` | any | `{}` | `DeviceMetadataAllResponse` | 1.14.0 | Reads the metadata of all devices the plugin may see. |
| `devices.feed.subscribe` | instance | `FeedRequest` | `{}` | 1.14.0 | Starts feed.event for the state changes the plugin may see, one at a time. A plugin that is slow gets only the newest state of a device. |
| `devices.feed.unsubscribe` | instance | `FeedRequest` | `{}` | 1.14.0 | Stops feed.event. |
| `settings.config.get` | any | `InstanceIdRequest` | `SettingsConfigGetResponse` | 1.14.0 | Reads the configuration of an instance. |
| `settings.config.save` | any | `SettingsConfigSaveRequest` | `{}` | 1.14.0 | Saves the configuration of an instance. |
| `settings.config.delete` | any | `InstanceIdRequest` | `{}` | 1.14.0 | Deletes the configuration of an instance. |
| `settings.value.get` | any | `SettingsValueGetRequest` | `SettingsValueGetResponse` | 1.14.0 | Reads a setting. A saved null reads like a setting that does not exist. |
| `settings.value.save` | any | `SettingsValueSaveRequest` | `{}` | 1.14.0 | Saves a setting. |
| `cache.get` | any | `KeyRequest` | `CacheValueResponse` | 1.14.0 | Reads a cached value. |
| `cache.get_delete` | any | `KeyRequest` | `CacheValueResponse` | 1.14.0 | Reads a cached value and removes it in one step. |
| `cache.set` | any | `CacheSetRequest` | `{}` | 1.14.0 | Caches a value. |
| `cache.try_set` | any | `CacheSetRequest` | `CacheTrySetResponse` | 1.14.0 | Caches a value unless the key has one. |
| `cache.remove` | any | `KeyRequest` | `{}` | 1.14.0 | Removes a cached value. |
| `storage.exists` | any | `KeyRequest` | `StorageExistsResponse` | 1.14.0 | Says whether an object exists. |
| `storage.metadata` | any | `KeyRequest` | `StorageMetadataResponse` | 1.14.0 | Gives size and times of an object. |
| `storage.delete` | any | `KeyRequest` | `StorageDeleteResponse` | 1.14.0 | Deletes an object. |
| `storage.limits` | any | `{}` | `StorageLimitsResponse` | 1.14.0 | Gives the limits of the storage. |
| `storage.put` | any | `StoragePutRequest` | `{}` | 1.14.0 | Stores a small object in one call. |
| `storage.read.open` | any | `KeyRequest` | `StorageReadOpenResponse` | 1.14.0 | Starts reading an object and gives its first chunk. |
| `storage.read.next` | any | `StorageHandleRequest` | `StorageChunkResponse` | 1.14.0 | Gives the next chunk of an object. |
| `storage.write.open` | any | `StorageWriteOpenRequest` | `StorageWriteOpenResponse` | 1.14.0 | Starts writing an object in chunks. |
| `storage.write.chunk` | any | `StorageWriteChunkRequest` | `{}` | 1.14.0 | Writes the next chunk of an object. |
| `storage.write.commit` | any | `StorageHandleRequest` | `{}` | 1.14.0 | Ends writing; only now the object exists. |
| `storage.list.open` | any | `StorageListOpenRequest` | `StorageListResponse` | 1.14.0 | Starts listing keys and gives the first page. |
| `storage.list.next` | any | `StorageHandleRequest` | `StorageListResponse` | 1.14.0 | Gives the next page of keys. |
| `storage.close` | any | `StorageHandleRequest` | `{}` | 1.14.0 | Gives up reading, writing or listing before its end. |
| `data.protect` | any | `DataRequest` | `DataResponse` | 1.14.0 | Encrypts bytes with a key of the instance; blocks and other operations of the type share one of their own. |
| `data.unprotect` | any | `DataRequest` | `DataResponse` | 1.14.0 | Decrypts bytes that data.protect encrypted for the same instance. |
| `scenes.list` | any | `{}` | `SceneListResponse` | 1.14.0 | Lists the scenes. |
| `scenes.activate` | any | `SceneIdRequest` | `{}` | 1.14.0 | Activates a scene. |
| `push.list` | any | `UserIdRequest` | `PushListResponse` | 1.14.0 | Lists the push devices of a user. |
| `push.delete` | any | `PushDeleteRequest` | `{}` | 1.14.0 | Deletes a push device whose token is dead. |
| `oauth.tokens` | any | `InstanceIdRequest` | `OAuthTokensResponse` | 1.14.0 | Gives the current OAuth tokens of an instance. |
| `peers.list` | any | `{}` | `PeersListResponse` | 1.14.0 | Lists the plugin instances that take calls. |
| `peers.invoke` | any | `PeerInvokeRequest` | `PeerResponse` | 1.14.0 | Calls another plugin. |
| `notify.outputs` | any | `{}` | `NotifyOutputsResponse` | 1.14.0 | Lists the running output instances of this plugin. |
| `notify.send` | any | `NotifySendRequest` | `{}` | 1.14.0 | Sends a notification through an output instance of this plugin. |
| `notify.test` | any | `NotifySendRequest` | `NotificationTestResponse` | 1.14.0 | Sends a test notification through an output instance of this plugin and says how each channel did. |
| `issue.raise` | instance, type | `IssueReport` | `{}` | 1.14.0 | Shows a problem to the people of the home; of the type only a repair flow can. |
| `issue.clear` | instance, type | `IssueClearRequest` | `{}` | 1.14.0 | Takes a problem back once it is solved; of the type only a repair flow can. |
| `audit.write` | any | `AuditWriteRequest` | `{}` | 1.14.0 | Writes an entry into the audit log. |
| `connection.acquire` | instance | `ConnectionResourceRequest` | `ConnectionHeldResponse` | 1.14.0 | Tries to become the only replica that holds a connection. Answer connection.lost, or look with connection.is_owned: another replica can take it over. |
| `connection.is_owned` | instance | `ConnectionResourceRequest` | `ConnectionHeldResponse` | 1.14.0 | Says whether this replica still holds a connection. |
| `connection.release` | instance | `ConnectionResourceRequest` | `{}` | 1.14.0 | Gives a connection up. |
| `connection.command` | instance | `ConnectionCommandRequest` | `{}` | 1.14.0 | Sends a device command to the replica that holds the connection. |
| `connection.resync` | instance | `ConnectionResourceRequest` | `{}` | 1.14.0 | Asks the replica that holds the connection to resync. |
| `camera.signal` | instance | `CameraSignalRequest` | `{}` | 1.14.0 | Hands a signal of the camera to the viewer. |
| `metrics.report` | any | `MetricsReportRequest` | `{}` | 1.14.0 | Reports measurements for the host's metrics. |
| `egress.proxy` | any | `{}` | `EgressProxyResponse` | 1.14.0 | Gives the proxy that requests to the outside go through. |
| `tls.trust` | any | `{}` | `TlsTrustResponse` | 1.14.0 | Gives the certificate authorities the home trusts besides the public ones. |
| `tls.accepted` | any | `TlsAcceptedRequest` | `{}` | 1.14.0 | Reports that a server's certificate was accepted. |
| `tls.rejected` | any | `TlsRejectedRequest` | `{}` | 1.14.0 | Reports a server certificate that was refused, so that the operator can trust it. |
| `script.devices.control` | run | `DeviceCommandRequest` | `DeviceCommandResult` | 1.14.0 | Sends a command to a device as the workflow's owner. |
| `script.devices.raw_properties` | run | `DeviceRawPropertiesRequest` | `DeviceCommandResult` | 1.14.0 | Writes vendor properties of a device as the workflow's owner. |
| `script.devices.get` | run | `DeviceIdRequest` | `DeviceDetail` | 1.14.0 | Gives one device in detail. |
| `script.devices.list` | run | `{}` | `DeviceListResponse` | 1.14.0 | Lists the devices the workflow's owner may see. |
| `script.devices.many` | run | `DeviceIdsRequest` | `DeviceDetailsResponse` | 1.14.0 | Gives several devices in detail. |
| `script.devices.history` | run | `DeviceHistoryRequest` | `DeviceHistory` | 1.14.0 | Gives the recent measurements and state changes of a device. |
| `script.scenes.activate` | run | `SceneIdRequest` | `SceneActivation` | 1.14.0 | Activates a scene. |
| `script.scenes.list` | run | `{}` | `SceneListResponse` | 1.14.0 | Lists the scenes the workflow's owner may see. |
| `script.scenes.get` | run | `SceneIdRequest` | `SceneDetail` | 1.14.0 | Gives one scene in detail. |
| `script.workflows.list` | run | `{}` | `WorkflowListResponse` | 1.14.0 | Lists the workflows of the owner. |
| `script.workflows.get` | run | `WorkflowIdRequest` | `WorkflowResponse` | 1.14.0 | Gives one workflow in detail. |
| `script.workflows.trigger` | run | `WorkflowTriggerRequest` | `WorkflowTriggerResponse` | 1.14.0 | Runs another workflow and gives its outputs. |
| `script.helpers.get` | run | `HelperIdRequest` | `HelperGetResponse` | 1.14.0 | Reads a helper. |
| `script.helpers.list` | run | `HelperListRequest` | `HelperListResponse` | 1.14.0 | Lists the helpers. |
| `script.helpers.set` | run | `HelperSetRequest` | `{}` | 1.14.0 | Sets a helper. |
| `script.helpers.increment` | run | `HelperIncrementRequest` | `{}` | 1.14.0 | Adds to a counter in one step. |
| `script.rooms` | run | `{}` | `RoomListResponse` | 1.14.0 | Lists the rooms. |
| `script.home` | run | `{}` | `Home` | 1.14.0 | Gives the home and its settings. |
| `script.notify` | run | `NotificationRequest` | `{}` | 1.14.0 | Sends a notification, to the workflow's owner unless a user is named. |
| `script.clock` | run | `{}` | `ClockResponse` | 1.14.0 | Gives the host's time. |
| `script.http_check` | run | `HttpCheckRequest` | `HttpCheckResponse` | 1.14.0 | Says whether a block may call an address. |
| `block.secret` | run | `BlockSecretRequest` | `BlockSecretResponse` | 1.14.0 | Gives the plain values of a secret input. |

<!-- </host-operations> -->
