# reeve-plugin

Write plugins for [Reeve](https://github.com/reeve-iot/reeve), the self-hosted smart home, in Rust.

A plugin is a program that Reeve starts next to its .NET plugins. It is installed, signed, granted and updated like them.
The crate wraps the C interface of the host (`native/include/reeve.h`) so that a plugin needs no `unsafe`.

```toml
[dependencies]
reeve-plugin = { git = "https://github.com/reeve-iot/reeve-sdk", tag = "v1.14.0" }
serde = { version = "1", features = ["derive"] }

[dev-dependencies]
reeve-plugin = { git = "https://github.com/reeve-iot/reeve-sdk", tag = "v1.14.0", features = ["harness"] }
```

Plugins run on Linux with glibc, on x64 and arm64. Building one takes a C compiler for the target, which Rust needs for
linking anyway: the crate builds a stub of the host's library with it. The real library is on the host.

For the other architecture name its compiler twice, once for the crate and once for Cargo:

```bash
export CC_aarch64_unknown_linux_gnu=aarch64-linux-gnu-gcc
export CARGO_TARGET_AARCH64_UNKNOWN_LINUX_GNU_LINKER=aarch64-linux-gnu-gcc
cargo build --release --target aarch64-unknown-linux-gnu
```
