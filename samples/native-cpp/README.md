# A plugin in C++

A complete native plugin in one C++20 file. It does the same as the [sample in C](../native-c/README.md): a lamp that Reeve
can switch, and the workflow block `sample-native-cpp.kelvin`, which converts a color temperature. The lamp exists only in
memory, so the sample needs no hardware.

| File | What it is |
|---|---|
| `plugin.cpp` | The plugin |
| `reeve-plugin.json` | The manifest, with the `declared` section that the author of a native plugin writes |
| `Makefile` | The build for `linux-x64` and `linux-arm64` |

The JSON library is the cJSON of the sample in C, in `../native-c/vendor`. Any other one works as well.

The [guide for native plugins](../../native/README.md) explains the C interface and lists every operation.
[`devices.md`](../../native/devices.md) has the keys of the commands for every type of device.

## Build

On Debian or Ubuntu:

```bash
sudo apt-get install make clang lld g++-x86-64-linux-gnu g++-aarch64-linux-gnu
```

```bash
make -C samples/native-cpp
```

The programs are `build/linux-x64/sample-native-cpp` and `build/linux-arm64/sample-native-cpp`.

For a copy outside this repository put the files of [`vendor`](../native-c/vendor) into a folder `vendor` beside
`plugin.cpp`, unpack `reeve-native-<version>.tar.gz` of a [release](https://github.com/reeve-iot/reeve-sdk/releases), and name
both:

```bash
make NATIVE=path/to/reeve-native VENDOR=vendor
```

The Makefile links with `-static-libstdc++ -static-libgcc`, so the C++ library is part of the program. Keep that: a program
built with a newer compiler can otherwise need a newer `libstdc++` than the host has.

## Pack

```bash
cd samples/native-cpp
```

```bash
reeve-plugindev pack --build linux-x64=build/linux-x64 --build linux-arm64=build/linux-arm64 --unsigned
```

[`reeve-plugindev`](../../docs/plugin-dev-cli.md#pack-for-a-native-plugin) checks the manifest and both programs and
writes the release to `reeve-plugin-pack/`. Sign a release for others with `--key` instead of `--unsigned`.

## Test

The test harness of the Rust crate drives a plugin in C++ as well, so the tests are in Rust.
`languages/rust/suite/tests/sample_cpp.rs` starts this sample without a host, and it has to pass the same tests as the one in
C. From the root of the repository:

```bash
cargo test --manifest-path languages/rust/Cargo.toml --test sample_cpp
```

A plugin of your own needs a small Rust package in a folder beside `plugin.cpp`. This one expects `reeve.h` in `include` and cJSON
in `vendor`, and has four files:

`Cargo.toml`

```toml
[package]
name = "plugin-tests"
version = "0.0.0"
edition = "2024"
publish = false

[dev-dependencies]
reeve-plugin = { version = "1.15", features = ["harness"] }
serde_json = "1"

[build-dependencies]
cc = "1"
```

`build.rs` compiles the plugin with its `main` under another name:

```rust
fn main() {
    for source in ["../plugin.cpp", "../include", "../vendor", "entry.cpp"] {
        println!("cargo::rerun-if-changed={source}");
    }
    cc::Build::new()
        .cpp(true)
        .std("c++20")
        .define("main", "plugin_main")
        .include("../include")
        .include("../vendor")
        .files(["../plugin.cpp", "../vendor/cJSON.c", "entry.cpp"])
        .compile("plugin");
}
```

`entry.cpp` gives this function a name that Rust can call. A renamed `main` has to end with a `return`:

```cpp
int plugin_main(int argc, char **argv);

extern "C" int plugin_entry(int argc, char **argv) {
  return plugin_main(argc, argv);
}
```

`src/lib.rs` has the tests:

```rust
#![cfg(test)]

use std::ffi::{c_char, c_int};

use reeve_plugin::harness::Harness;
use serde_json::{Value, json};

unsafe extern "C" {
    fn plugin_entry(argc: c_int, argv: *mut *mut c_char) -> c_int;
}

#[test]
fn the_lamp_is_reported() {
    let harness = Harness::main(|| assert_eq!(unsafe { plugin_entry(0, std::ptr::null_mut()) }, 0));
    let lamp = harness.create(json!({ "name": "Desk" }));
    lamp.start().unwrap();
    assert_eq!(harness.asked::<Value>("device.discovered").len(), 1);
    lamp.stop().unwrap();
}
```

## What to copy

- `answer` runs the work of a callback and replies exactly once. No exception may leave a callback, so it turns each into
  a failure: a `failure` with its code and details, any other with its text.
- `failure` is what the plugin throws when it refuses something. `last_failure` makes one of what Reeve refused, so its code,
  message and details reach whoever asked.
- `reeve_text` and `json` free what they hold. What the library returned goes back with `reeve_free`, and nothing else does.
- The functions that Reeve calls are `extern "C"`, and `static` so that their names cannot clash with those of a library.
- A call gets its own `reeve_host`. Use it for what the call asks of Reeve, and only until the reply. The one from `create` is
  for everything else.
- Every callback runs on threads of the library, and calls can overlap. The lamp holds its mutex from the change until Reeve
  has taken the report, so that the reports arrive in the order of the changes. Never hold a lock like this while you ask
  something that comes back to the plugin, such as `peers.invoke` or `connection.command`.
- Check a whole command before you act on it. The lamp refuses a command it knows only in part and stays as it is.
