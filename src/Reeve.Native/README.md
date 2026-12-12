# Reeve.Native

`libreeve`: the workload session client of `Reeve.Adapters.Protocol`, compiled with NativeAOT into a C shared library
(`libreeve.so`, soname `libreeve.so.1`) for `linux-x64` and `linux-arm64`. The exported API is
[`include/reeve.h`](include/reeve.h); the symbols are versioned and prefixed `reeve_`.

The project is not a NuGet package. CI publishes the library for each runtime identifier, checks that the header
declares exactly the exported symbols, and runs the Rust bindings in `languages/native/rust` against it. It is
experimental and not released.
