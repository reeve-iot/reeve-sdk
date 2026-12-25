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

The plugin runs in a pool whose setting Python gives it such a version.

[`reeve-python build`](dev/README.md) builds a plugin and its packages for both platforms.

## How a plugin behaves

- **Operations of the plugin.** `reeve.Plugin` has a method for each, `health_get` for `health.get`. A plugin answers those
  that its class overrides. Each gets the `Host` of the call and the request, and returns the answer or `None` for an
  empty one. Operations that Reeve asks without an instance, such as `block_execute` or `config_flow_start`, are class
  methods. So are `repair_flow_start` and `repair_flow_submit`, which get the instance, or `None` when it does not run,
  before the `Host`.
- **Operations of Reeve.** `Host` has a method for each, `await self.host.device_state({...})` for `device.state`.
- **Records.** Requests and answers are dictionaries with the members of the JSON. `reeve.records` has their types, so a
  type checker finds a wrong name or a missing member. A newer Reeve can send members and values that the types do not
  list: pass over what the plugin does not know. A plugin that has `from __future__ import annotations` can import the
  types below `if TYPE_CHECKING:`, which saves a little time and memory at the start.
- **Newer operations.** `reeve.operation("name")` marks a method that answers an operation this package does not have yet,
  and `host.call("name", request)` asks for one.
- **One event loop.** All of it runs on one asyncio event loop, so a call that blocks holds up every instance of the
  plugin; use `asyncio.to_thread` for one. A call that Reeve gives up is cancelled as an asyncio task.
- **Life.** The instance is made when it is started or first asked, so a failure in `__init__` fails the start with its
  text. Calls can come before `start` is done and after `stop`.
- **Configuration.** `self.configuration` has every field the manifest declares: an `int` for an `Integer`, a `bool` for a
  `Boolean`, text for the others, and `None` for a field that was left empty.
- **Failures.** `reeve.PluginError(message, code, details)` is an answer for people and programs. Any other exception is
  the code `FAILED` with the type and the text of the exception, and a traceback in the log. `reeve.HostError` has the
  code, the message and the details of what Reeve refused; a method that lets it out fails with the same ones.
- **Log.** Use `logging`. A line has the level and the instance it was written for, whose log level applies. Tasks and
  `asyncio.to_thread` keep the instance; a thread that a library starts by itself does not. Such lines, and what the
  plugin prints, are in the log of the pool, which leaves lines out when there are many.

## Work on the package

`ruff check .`, `ruff format --check .`, `pyright` and `pytest` run in this directory. The tests need a C compiler: they
start plugins against a small library that plays `libreeve.so.1`.

`reeve/records.py` and `reeve/operations.py` are generated from `operations.json`. After a change to it run
`python codegen generate` and commit the result; `python codegen check` says whether they are up to date.
