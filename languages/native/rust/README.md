# reeve-native-sys

Raw Rust bindings to `libreeve`, the Reeve workload session client built with NativeAOT as a C shared library. A
sidecar written in Rust links it to talk to the backend's workload gateway instead of reimplementing the session
protocol: the HELLO handshake, the snapshot after every connect, acknowledged and de-duplicated commands, heartbeats,
the bounded outbound queue and reconnecting with backoff.

The crate is experimental and not published. The contract is the C header `reeve.h` shipped with the library;
these declarations mirror it.

## Linking

The build script reads `REEVE_NATIVE_LIB_DIR`, the directory holding `libreeve.so`, and fails without it. The library's
soname is `libreeve.so.1`, so the directory also needs that name at run time (the tarball CI produces contains both).

```bash
REEVE_NATIVE_LIB_DIR=/opt/libreeve/lib cargo build
```

Tests run with an rpath to that directory. A program that links the crate finds the library through the system
loader: install it, or set `LD_LIBRARY_PATH`.

## Use

1. Check `reeve_abi_version() >> 16 == REEVE_ABI_VERSION_MAJOR` before anything else.
2. Fill `reeve_session_config` (or use `reeve_session_create_from_environment` inside a Reeve workload) and
   `reeve_session_callbacks`, then `reeve_session_create` and `reeve_session_start`.
3. In `build_snapshot`, call `reeve_reply_snapshot` with the full current state before returning.
4. In `handle_command`, answer every command exactly once with `reeve_command_respond`, now or later, from any thread.
5. Publish with `reeve_session_publish_state`, `_discovered`, `_health` and `_data`.
6. `reeve_session_free` stops the session; no callback runs after it returns, so `user_data` can be dropped then.

Callbacks run on library threads and may overlap. A panic must not unwind out of a callback. Messages are the JSON of
the session protocol (camelCase, nulls omitted). See `tests/session.rs` for a complete session against a minimal
gateway.
