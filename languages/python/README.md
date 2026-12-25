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

## Devices that are polled

`reeve.polling` holds what every plugin repeats that asks a device or a service for its state. The plugin says how to
connect, how to refresh, and what its devices are:

```python
from collections.abc import Mapping

import reeve
from aiohttp import ClientSession
from lamp_library import Bridge
from reeve.devices import Device, Value, number, toggle
from reeve.polling import PollingPlugin
from reeve.records import DiscoveredLightDevice, LightDevice


class Lamp(Device):
    def __init__(self, lamp) -> None:
        super().__init__(lamp.id, lamp.name)
        self.lamp = lamp

    def description(self) -> DiscoveredLightDevice:
        power = toggle("on", "Power", controllable=True)
        level = number("level", "Brightness", controllable=True, minimum=0, maximum=100, unit="percent")
        return {"deviceKind": "light", **self.identity, "state": power, "brightness": level}

    def state(self) -> LightDevice:
        return {"type": "Light", **self.identity, "online": True, "isOn": self.lamp.on, "brightness": self.lamp.level}

    async def command(self, values: Mapping[str, Value]) -> None:
        for key, value in values.items():
            match key, value:
                case "light.isOn", bool(is_on):
                    await self.lamp.switch(is_on)
                case "light.brightness", int(level) | float(level):
                    await self.lamp.dim(round(level))
                case _:
                    raise self.cannot_set(key)


class Lamps(PollingPlugin):
    interval = 10

    async def connect(self) -> None:
        session = await self.resources.enter_async_context(ClientSession())
        self.bridge = await Bridge.connect(session, self.configuration["address"])
        self.devices = [Lamp(lamp) for lamp in self.bridge.lamps]

    async def refresh(self) -> None:
        await self.bridge.update()


if __name__ == "__main__":
    reeve.run(Lamps)
```

- **Start.** `connect` and the first refresh are part of it, so a failure there fails the start with its text.
- **Failures.** When a later refresh raises, all devices go offline and `health.get` answers `Degraded` with the reason. The
  next one that succeeds brings them back. Raise a `reeve.PluginError` for a text that people understand.
- **Reports.** A state is reported when it changed, and otherwise every five minutes. A device whose state has `online`
  false goes offline by itself. `input.resync` describes and reports all of them again.
- **Commands.** `Device.command` gets a Python value for each key. A refresh follows, so the result shows at once.
  `channel_of("switch.channels[1].isOn")` is `("switch.channels[].isOn", 1)`.
- **Devices that come and go.** Set `self.devices` in `refresh`. One that is missing goes offline.
- **Closing.** What is in `self.resources`, an `AsyncExitStack`, is closed by the stop and by a start that fails.
- **Libraries that push.** Call `await self.report()` when there are new values and `await self.update()` when the
  connection changed. Let `refresh` raise while there is no connection.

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

**A block** finds its values in `request["inputs"]` by the name of the port. The code of a `PluginError`, or of the
`HostError` that a block lets out, is the code that the workflow can match in its error handling:

```python
@classmethod
async def block_execute(cls, host: reeve.Host, request: BlockExecuteRequest) -> BlockExecuteResponse:
    mired: float = request["inputs"]["Mired"]
    if mired <= 0:
        raise reeve.PluginError("Mired must be more than 0.", "NO_COLOR_TEMPERATURE")
    return {"outputs": {"Kelvin": 1_000_000 / mired}}
```

A plugin with several blocks tells them apart by `request["blockTypeId"]`.

**An alert subscriber** needs all of `alert_subscribe`, `alert_deliver` and `alert_unsubscribe`. The `Host` of
`alert_subscribe` can be kept until `alert_unsubscribe`. A subscriber that needs only the alerts leaves the other two empty.

## Tests

`reeve.testing` has a Reeve for tests. `Harness` makes the plugin from its class and its manifest, and the test asks it what
Reeve would ask, on its own event loop and without a pool:

```python
from pathlib import Path
from unittest import IsolatedAsyncioTestCase

import pytest
import reeve
from reeve.testing import Harness

from main import Lamp
from simulator import Simulator

MANIFEST = Path(__file__).parents[1] / "reeve-plugin.json"


class LampTests(IsolatedAsyncioTestCase):
    async def test_the_lamp_is_switched_on(self) -> None:
        async with Simulator() as device, Harness(Lamp, MANIFEST) as harness:
            lamp = harness.create(address=device.address)
            await lamp.start()
            assert harness.devices["lamp"]["friendlyName"] == "Lamp"
            await lamp.command("lamp", {"light.isOn": True})
            assert device.is_on
            assert harness.states["lamp"]["isOn"] is True

    async def test_a_lamp_that_is_away_fails_the_start(self) -> None:
        async with Harness(Lamp, MANIFEST) as harness:
            with pytest.raises(reeve.PluginError, match="does not answer"):
                await harness.create(address="127.0.0.1:1").start()
```

| To | use |
|---|---|
| Make an instance | `harness.create(address="192.0.2.10", port=80)`, with the fields as Python values, then `await lamp.start()` |
| Ask it | `await lamp.call("health.get")`, `await lamp.command("lamp", {"light.brightness": 40})` |
| Ask without an instance | `await harness.call("config_flow.start")` |
| See what it reported | `harness.devices`, `harness.states` and `harness.online` by source id, `harness.asked("device.event")` for the requests of any operation |
| Answer what it asks | `harness.answer("cache.get", {"value": "on"})`, with a record, a `reeve.HostError`, or a function that gets the request and returns or raises one |
| Wait for what it does by itself | `await harness.until(lambda: harness.states["lamp"]["isOn"])` |
| Let time pass for `reeve.polling` | `await harness.advance(300)`. It returns when the refreshes of that time are done; without it none happens after the start |
| Give a call up, as Reeve does | cancel the task that waits for it |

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
  fails the test; `Harness(Lamp, MANIFEST, patience=30)` waits longer.

## Work on the package

`ruff check .`, `ruff format --check .`, `pyright` and `pytest` run in this directory. The tests need a C compiler: they
start plugins against a small library that plays `libreeve.so.1`.

`reeve/records.py`, `reeve/operations.py` and `reeve/_contract.json` are generated from `operations.json`. After a
change to it run `python codegen generate` and commit the result; `python codegen check` says whether they are up to date.
