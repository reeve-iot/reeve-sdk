# Plugins in Python

`reeve` is a small asyncio package over `libreeve.so.1`. A plugin in Python is a [native plugin](../../native/README.md)
whose program loads the interpreter of the pool it runs in, so the plugin brings its code and packages but no Python.
The operations and their JSON are the ones of [`operations.json`](../../native/operations.json). [`example`](example)
is a complete plugin.

The build of a plugin holds:

| File | |
|---|---|
| `python-plugin` | The program, the `executable` of the manifest. `build-launcher.sh <output directory>` builds it for the machine it runs on |
| `reeve-python.json` | The Python the plugin needs: `{ "python": ">=3.12" }` for that version and every later one, or `{ "python": "3.14" }` for that version only, which a compiled package usually needs |
| `main.py` | The plugin. It ends with `reeve.run(...)` |
| `packages/` | The package `reeve` and everything else the plugin imports |

The plugin runs in a pool whose setting Python gives it such a version. All callbacks run on one event loop, so a call
that blocks holds up every instance of the plugin; use `asyncio.to_thread` for one. What the plugin prints or logs is in
the log of the pool.
