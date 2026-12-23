# Reeve.PluginNative

Reeve.PluginNative is the contract between the Reeve home-automation host and a native plugin, written in Rust, C or any other language with a C interface: the list of operations that either side asks for and the records they carry as JSON. The host's `libreeve` and the tools of the SDK use it.

Install it from NuGet:

```
dotnet add package Reeve.PluginNative
```

A native plugin does not reference this package. It includes the C header `reeve.h`, which stands in [`native/`](https://github.com/reeve-iot/reeve-sdk/tree/main/native) of the SDK repository, and links `libreeve.so.1`.

Source and issues: https://github.com/reeve-iot/reeve-sdk

Licensed under the MIT license.
