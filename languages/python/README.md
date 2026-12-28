# Plugins in Python

`reeve` is a small asyncio package for [Reeve](https://github.com/reeve-iot/reeve) plugins. A plugin in Python is a
[native plugin](../../native/README.md) whose program loads the interpreter of the pool it runs in, so the plugin brings
its code and packages but no Python. The command `reeve-python new` makes one to start from: a lamp on the local network
with a config flow. [`example`](example) is the same plugin with a workflow block.

## From an empty directory to a package

You need Linux, [`uv`](https://docs.astral.sh/uv/) 0.14 or newer and the .NET 11 SDK for the packing tool.

**Make the plugin.** Its directory gets the name of its `pluginTypeId`. The packages
[`reeve-plugin`](https://pypi.org/project/reeve-plugin/) and [`reeve-plugin-dev`](https://pypi.org/project/reeve-plugin-dev/)
are on PyPI and files of each [release of the SDK](https://github.com/reeve-iot/reeve-sdk/releases), from 1.15.0 on:

```bash
uvx --from reeve-plugin-dev reeve-python new acme-lamp
cd acme-lamp
```

**Check and test it.** The simulator in `tests` plays the lamp, and no Reeve is needed:

```bash
uv run ruff check .
uv run ruff format --check .
uv run pyright
uv run pytest
```

`uv run --isolated --python 3.14 pytest` runs the tests on another Python.

**Build and pack it** for both platforms:

```bash
uv run reeve-python build
dotnet tool restore
dotnet tool run reeve-plugindev pack \
    --build linux-x64=build/linux-x64 --build linux-arm64=build/linux-arm64 --unsigned
```

The package is in `reeve-plugin-pack`.

**Publish it** from GitHub. The workflow of the plugin does all of the above for `main` and for each pull request. A tag such
as `v1.0.0` also packs that version, and a second job signs it and pushes it to `ghcr.io` under the name of the repository.
That job runs nothing of the plugin. It signs with the key in the secret `REEVE_PLUGIN_SIGNING_KEY` and the label in the variable `REEVE_PLUGIN_SIGNED_BY`; without a key it stops, unless the
variable `ALLOW_UNSIGNED` is `true`. The guide of `reeve-plugindev` says [how to make a
key](../../docs/plugin-dev-cli.md#pack-publish-one-build-per-target-framework).

## The files of a plugin

| File | |
|---|---|
| `main.py` | The plugin. It ends with `reeve.run(...)`. Other modules and packages beside it go into the build too |
| `reeve-plugin.json` | [The manifest](../../docs/plugin-dev-cli.md#pack-for-a-native-plugin). `executable` is always `python-plugin`. `minSdkVersion` is the SDK version of the newest operation or value the plugin uses, and at least 1.15.0. The documentation of each method names the version, and so does the column *Since* of [the operations](../../native/README.md#versions) |
| `pyproject.toml` | The packages the plugin needs. Add one with `uv add`. The versions of `reeve-plugin` and `reeve-plugin-dev` and the addresses of their release are here too |
| `uv.lock` | Their exact versions, for every platform. Commit it: the build takes nothing else |
| `tests/` | The tests and the simulator, which stay out of the build |
| `.config/dotnet-tools.json` | The version of `reeve-plugindev`. Keep it at the one of `reeve-plugin` and `reeve-plugin-dev` in `pyproject.toml` |
| `.github/workflows/` | The workflow that checks and publishes the plugin. It lists the versions of Python the tests run on |

The manifest has the names and the descriptions that people see. It also says what the plugin has: the fields of its
configuration, a config flow in `supportsConfigFlow`, and each block with its ports.

## Python versions and compiled packages

The member `python` of the manifest says which Python the plugin runs on. A pool whose setting Python gives it another one
does not run it.

| | Use it when |
|---|---|
| `"python": { "minimum": "3.12" }` | Every package is pure Python or built for the stable ABI. The plugin runs on this version and every later one |
| `"python": { "versions": ["3.14", "3.15"] }` | A package is built for each version of Python. The plugin runs on these and no other |

`requires-python` in `pyproject.toml` has to allow the same versions. Start with `minimum`: the build names a package that
does not fit it.

- A compiled package needs a wheel for x86-64 and one for arm64 that run with glibc 2.40 or older.
- The builds of both platforms together, with all packages, must stay below 50 MiB.
- A package without a wheel must be pure Python and named in `build-from-source`, as the example does with `reeve-plugin`,
  which it takes from a directory.

[`dev`](dev/README.md) has the details of the build.

## How a plugin behaves

The operations and their JSON are the ones of [`operations.json`](../../native/operations.json).

- **Operations of the plugin.** `reeve.Plugin` has a method for each, `health_get` for `health.get`. A plugin answers those
  that its class overrides. Each gets the `Host` of the call and the request, and returns the answer or `None` for an
  empty one. Operations that Reeve asks without an instance, such as `block_execute` or `config_flow_start`, are class
  methods. So are `repair_flow_start` and `repair_flow_submit`, which get the instance, or `None` when it does not run,
  before the `Host`. The names of this form, such as `view_build`, belong to the package, and a new operation brings a new
  one; a leading `_` keeps your own methods apart from them. A method that has the name of an operation and cannot answer
  it, because it is no coroutine or no class method, is refused when the plugin runs.
- **Operations of Reeve.** `Host` has a method for each, `await self.host.device_state({...})` for `device.state`.
- **Records.** Requests and answers are dictionaries with the members of the JSON. `reeve.records` has their types, so a
  type checker finds a wrong name or a missing member. A newer Reeve can send members and values that the types do not
  list: pass over what the plugin does not know. A plugin that has `from __future__ import annotations` can import the
  types below `if TYPE_CHECKING:`, which saves a little time and memory at the start.
- **Newer operations.** `reeve.operation("name")` marks a method that answers an operation this package does not have yet,
  and `host.call("name", request)` asks for one.
- **One event loop.** All of it runs on one asyncio event loop, so a call that blocks holds up every instance of the
  plugin; use `asyncio.to_thread` for one. A call that Reeve gives up is cancelled as an asyncio task.
- **Processes.** `sys.executable` is a Python with the packages of the plugin, so `subprocess.run([sys.executable, "-c", ...])`
  and `ProcessPoolExecutor` work. Before Python 3.14 a pool of processes needs
  `mp_context=multiprocessing.get_context("spawn")`: the default there copies the running plugin with the locks its threads
  hold.
- **Life.** The instance is made when it is started or first asked, so a failure in `__init__` fails the start with its
  text. Calls can come before `start` is done and after `stop`.
- **Configuration.** `self.configuration` has every field the manifest declares: an `int` for an `Integer`, a `bool` for a
  `Boolean`, text for the others, and `None` for a field that was left empty.
- **Failures.** `reeve.PluginError(message, code, details)` is an answer for people and programs. Any other exception is
  the code `FAILED` with the type and the text of the exception, and a traceback in the log. So is `sys.exit()` in a method
  that Reeve asks: it does not end the plugin. `reeve.HostError` has the code, the message and the details of what Reeve
  refused; a method that lets it out fails with the same ones.
- **Log.** Use `logging`. A line has the level and the instance it was written for, whose log level applies. Tasks and
  `asyncio.to_thread` keep the instance; a thread that a library starts by itself does not. Such lines, and what the
  plugin prints, are in the log of the pool, which leaves lines out when there are many.

## Devices that are polled

Most plugins ask a device or a service for its state again and again. `reeve.polling` does what they all repeat, and
the plugin says how to connect, how to refresh, and what its devices are. [`main.py`](example/main.py) of the example is
such a plugin. With a library and an HTTP session it looks like this:

```python
class Lamps(PollingPlugin):
    interval = 10

    async def connect(self) -> None:
        session = await self.resources.enter_async_context(ClientSession())
        self.bridge = await Bridge.connect(session, self.configuration["address"])
        self.devices = [Lamp(lamp) for lamp in self.bridge.lamps]

    async def refresh(self) -> None:
        await self.bridge.update()
```

- **Start.** `connect` and the first refresh are part of it, so a failure there fails the start with its text.
- **Failures.** When a later refresh raises, all devices go offline and `health.get` answers `Degraded` with the reason. The
  next one that succeeds brings them back. Raise a `reeve.PluginError` for a text that people understand.
- **Reports.** A state is reported when it changed, and otherwise every five minutes. A device whose state has `online`
  false goes offline by itself. `input.resync` describes and reports all of them again.
- **Commands.** `Device.command` gets a Python value for each key; [`devices.md`](../../native/devices.md) lists the keys of every
  type of device. A refresh follows, so the result shows at once.
  `channel_of("switch.channels[1].isOn")` is `("switch.channels[].isOn", 1)`. For a device that goes on answering with its
  old state for a moment, `settle_time = 0.5` puts half a second before that refresh.
- **Errors of the library in a command.** With `command_errors = BridgeError`, or a tuple of classes, such a command fails with
  a text for people, "Hall did not take the command: " and the text of the exception. Any other exception, except a
  `reeve.PluginError`, is logged with its traceback as a mistake of the plugin.
- **Devices that come and go.** Set `self.devices` in `refresh`. One that is missing goes offline.
- **Closing.** What is in `self.resources`, an `AsyncExitStack`, is closed by the stop and by a start that fails.
- **Libraries that push.** Call `self.report()` when there are new values and `self.update()` when the connection changed. Let
  `refresh` raise while there is no connection. Both are awaited; a plain function that the library calls back starts them
  with `self.run_in_background(self.report())`.
- **Work in the background.** `run_in_background` also takes a loop that listens to the device. A failure is logged, and the
  stop, or a start that fails, cancels the work and waits for its end before it closes `self.resources`. When instances share a
  socket, a callback can run as the instance that opened it, and what `run_in_background` starts still belongs to its own.

`reeve.devices` works without `reeve.polling` too: `values_of(request["command"])` gives the values of a command.

## Flows, blocks and alerts

They are operations like the others. For flows, `from reeve import flows` has functions that make the steps and answers.

**A config flow** gives its first step in `config_flow_start` and says in `config_flow_submit` what follows a step. This
one asks for an address, waits for the button of a bridge and ends in the configuration:

```python
@classmethod
async def config_flow_start(cls, host: reeve.Host, request: Empty) -> ConfigFlowStep:
    return flows.form("user", "Bridge", [flows.field("address", "Address")])


@classmethod
async def config_flow_submit(cls, host: reeve.Host, request: ConfigFlowSubmitRequest) -> FlowSubmitResponse:
    if request["stepId"] == "user":
        return flows.next_step(flows.polling("link", "Press the button on the bridge", 2))
    address = request["priorStepAnswers"]["user"]["address"]
    key = await pair(address)
    if key is None:
        return flows.poll("link", 2)
    return flows.finish({"address": address, "key": key})
```

| Step | |
|---|---|
| `form` | Fields to fill in, each a `field` |
| `info` | A text and a button to go on |
| `polling` | Waits: it is submitted without answers after each interval |
| `validate` | Is submitted by itself, once, for a short check |
| `oauth2` | A sign-in with the vendor |

| Answer | |
|---|---|
| `next_step` | Another step. One with the same id takes the place of the current one, for example to show progress |
| `poll` | Nothing yet, ask again |
| `retry` | The answers are wrong: the same step with a message |
| `finish` | The end, for a config flow with the configuration |
| `error` | The end, with a failure that people read |

- The start of a config flow cannot ask Reeve for anything, a submit can.
- Keep nothing between two steps but what is in their answers. The next one can reach another process of the plugin, and
  the same one can come twice.

**A repair flow** has the same steps. The class names its flows in `facts`, and an issue points at one:

```python
SIGN_IN = "sign-in"


class Bridge(reeve.Plugin):
    facts: ClassVar[NativePluginFacts] = {"repairFlowIds": [SIGN_IN]}

    async def ask_for_a_key(self) -> None:
        issue: IssueReport = {
            "code": "KEY",
            "severity": "Error",
            "message": "The key is wrong.",
            "repairFlowId": SIGN_IN,
        }
        await self.host.issue_raise(issue)
```

Reeve starts only the flows that `facts` names, so a plugin with one need not look at `request["repairFlowId"]`. When a
repair finishes, Reeve takes the issue back, but changes no configuration. A repair that asks for a new key reads the
configuration of `request["pluginInstanceId"]` with `host.settings_config_get`, saves all of it with the new key with
`host.settings_config_save`, and hands the key to the instance when there is one.

**An action** of an instance, which `menu_get` names, has the same steps in `action_flow_start` and `action_flow_submit`.

**A block** finds its values in `request["inputs"]` by the name of the port, see `block_execute` in the
[example](example/kelvin.py). The code of a `PluginError`, or of the `HostError` that a block lets out, is the code that the
workflow can match in its error handling. A plugin with several blocks tells them apart by `request["blockTypeId"]`.

**An alert subscriber** needs all of `alert_subscribe`, `alert_deliver` and `alert_unsubscribe`. The `Host` of
`alert_subscribe` can be kept until `alert_unsubscribe`. A subscriber that needs only the alerts leaves the other two empty.

## Tests

`reeve.testing` has a Reeve for tests. `Harness` makes the plugin from its class and its manifest, and the test asks it what
Reeve would ask, on its own event loop and without a pool. This is one of the [tests of the
example](example/tests/test_main.py):

```python
class LampTests(IsolatedAsyncioTestCase):
    async def test_a_command_reaches_the_lamp(self) -> None:
        async with Simulator() as device, Harness(LampPlugin, MANIFEST) as harness:
            lamp = harness.create(address="127.0.0.1", port=device.port)
            await lamp.start()
            assert harness.devices["4c1f"]["friendlyName"] == "Desk lamp"
            assert harness.states["4c1f"]["isOn"] is False
            await lamp.command("4c1f", {"light.isOn": True, "light.brightness": 40})
            assert (device.state["on"], device.state["brightness"]) == (True, 40)
            assert (harness.states["4c1f"]["isOn"], harness.states["4c1f"]["brightness"]) == (True, 40)
```

Test with the real library of the device against a simulator that speaks its protocol over a socket. A stand-in for a class
of the library hides where the library behaves differently.

| To | use |
|---|---|
| Make an instance | `harness.create(address="192.0.2.10", port=80)`, with the fields as Python values, then `await lamp.start()` |
| Ask it | `await lamp.call("health.get")`, `await lamp.command("lamp", {"light.brightness": 40})` |
| Ask without an instance | `await harness.call("config_flow.start")` |
| See what it reported | `harness.devices`, `harness.states` and `harness.online` by source id, `harness.asked("device.event")` for the requests of any operation |
| Answer what it asks | `harness.answer("cache.get", {"value": "on"})`, with a record, a `reeve.HostError`, or a function that gets the request and returns or raises one |
| Wait for what it does by itself | `await harness.until(lambda: harness.states["lamp"]["isOn"])` |
| Let time pass for `reeve.polling` | `await harness.advance(300)`. It returns when the refreshes of that time are done; without it none happens after the start, except the one that follows a command. A `settle_time` takes no real time |
| Give a call up, as Reeve does | cancel the task that waits for it |

- A text in a command says its kind: `await lamp.command("lamp", {"light.effect": {"kind": "OpenEnum", "textValue": "Sunset"}})`.
- A failure of the plugin is a `reeve.PluginError` with the code, message and details that Reeve would get. The exception
  behind it is its `__cause__`.
- Each record, of the plugin and of the test, is checked against `operations.json`. A wrong one of the plugin is refused as
  Reeve does it, and also fails the test when the plugin passes over that. The check is stricter in one thing: it refuses
  a member that the contract does not have, which Reeve would ignore.
- An answer to a step of a flow that lacks what belongs to its kind, such as `Next` without `step`, is refused as well.
- A report needs no answer. Any other question that the test has no answer to fails the test.
- `Harness` refuses what Reeve refuses, with the same codes: operations that belong together and are not all answered, an
  operation it does not know, one that does not go with the kind of its `Host`, and a `Host` used after its call.
  It does not look at permissions.
- As in Reeve, a state that is reported before its device is lost, and a report of a state makes the device reachable
  again, whatever the member `online` of the state says.
- At the end of the block the instances that were started are stopped. An answer that takes longer than ten seconds
  fails the test; `Harness(LampPlugin, MANIFEST, patience=30)` waits longer.

## Work on the package

`ruff check .`, `ruff format --check .`, `pyright` and `pytest` run in this directory. The tests need a C compiler: they
start plugins against a small library that plays `libreeve.so.1`. The example is a project of its own: run its four checks
in `example`, with `uv run --locked`.

`reeve/records.py`, `reeve/_operations.py` and `reeve/_contract.json` are generated from
[`operations.json`](../../native/operations.json). After a change to it run `python codegen generate` and commit the
result; `python codegen check` says whether they are up to date.

The lock of the example holds the version and the dependency groups of the package. After a change to one of them run
`uv lock` in `example`.
