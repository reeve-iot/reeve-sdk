# A plugin in C

A complete native plugin in one C file: a lamp that Reeve can switch, and the workflow block `sample-native-c.kelvin`,
which converts a color temperature. The lamp exists only in memory, so the sample needs no hardware.

| File | What it is |
|---|---|
| `plugin.c` | The plugin |
| `reeve-plugin.json` | The manifest, with the `declared` section that the author of a native plugin writes |
| `Makefile` | The build for `linux-x64` and `linux-arm64` |
| `vendor/` | [cJSON](https://github.com/DaveGamble/cJSON) 1.7.19, MIT licence, unchanged |

The [guide for native plugins](../../native/README.md) explains the C interface and lists every operation.

## Build

On Debian or Ubuntu:

```bash
sudo apt-get install make clang lld gcc-x86-64-linux-gnu gcc-aarch64-linux-gnu
```

```bash
make -C samples/native-c
```

The programs are `build/linux-x64/sample-native-c` and `build/linux-arm64/sample-native-c`. They link against a stub of
`libreeve.so.1`; the host brings the real library, so a plugin never ships it.

## Pack

```bash
cd samples/native-c
```

```bash
reeve-plugindev pack --build linux-x64=build/linux-x64 --build linux-arm64=build/linux-arm64 --unsigned
```

[`reeve-plugindev`](../../docs/plugin-dev-cli.md#pack-for-a-native-plugin) checks the manifest and both programs and
writes the release to `reeve-plugin-pack/`. Sign a release for others with `--key` instead of `--unsigned`.

## Test

The test harness of the Rust crate drives a plugin in C as well. `languages/rust/suite/tests/sample_c.rs` starts this
sample without a host, switches the lamp and runs the block:

```bash
cd languages/rust && cargo test --test sample_c
```

## What to copy

- A call gets its own `reeve_host`. Use it for what the call asks of the host, and only until the reply. The one from
  `create` is for everything else.
- Every callback runs on threads of the host, and calls can overlap: the lamp keeps its state behind a mutex.
- Reply exactly once. When the host refuses something, `pass_on_failure` hands its code and message on.
- Free what the library returned with `reeve_free`, and nothing else with it.
