import asyncio
import json
import logging
from collections.abc import Callable, Mapping
from contextlib import asynccontextmanager
from pathlib import Path
from typing import Any
from unittest import IsolatedAsyncioTestCase

import pytest
from conftest import Pool, field

import reeve
from reeve.devices import Device, Value, number, toggle
from reeve.polling import PollingPlugin
from reeve.records import DiscoveredLightDevice, InputCommandRequest, LightDevice
from reeve.testing import Harness


class Bridge:
    """A bridge with lamps, as a library would show it: `lamps` has what the last `update` read."""

    def __init__(self) -> None:
        self.real: dict[str, dict[str, Any]] = {"hall": {"on": False, "level": 10}, "attic": {"on": True, "level": 80}}
        self.lamps: dict[str, dict[str, Any]] = {}
        self.failure: Exception | None = None
        self.refusal: Exception | None = None
        self.updates = 0
        self.is_open = False
        self.is_asked = asyncio.Event()
        self.may_answer = asyncio.Event()
        self.may_answer.set()
        self.closed: Callable[[], object] = lambda: None

    @asynccontextmanager
    async def opened(self):
        self.is_open = True
        try:
            yield self
        finally:
            self.is_open = False
            self.closed()

    async def update(self) -> None:
        self.updates += 1
        self.is_asked.set()
        await self.may_answer.wait()
        if self.failure is not None:
            raise self.failure
        self.lamps = {name: dict(lamp) for name, lamp in self.real.items()}


class Lamp(Device):
    def __init__(self, bridge: Bridge, key: str) -> None:
        super().__init__(key, bridge.real[key].get("name", key.title()))
        self.bridge, self.key = bridge, key

    def description(self) -> DiscoveredLightDevice:
        power = toggle("on", "Power", controllable=True)
        level = number("level", "Brightness", controllable=True, minimum=0, maximum=100, unit="percent")
        return {"deviceKind": "light", **self.identity, "state": power, "brightness": level}

    def state(self) -> LightDevice:
        lamp = self.bridge.lamps[self.key]
        online = lamp.get("online", True)
        return {"type": "Light", **self.identity, "online": online, "isOn": lamp["on"], "brightness": lamp["level"]}

    async def command(self, values: Mapping[str, Value]) -> None:
        if self.bridge.refusal is not None:
            raise self.bridge.refusal
        for key, value in values.items():
            match key, value:
                case "light.isOn", bool(is_on):
                    self.bridge.real[self.key]["on"] = is_on
                case "light.brightness", int(level) | float(level):
                    self.bridge.real[self.key]["level"] = round(level)
                case _:
                    raise self.cannot_set(key)


class BridgeError(Exception):
    pass


class Lamps(PollingPlugin):
    interval = 10
    command_errors = BridgeError
    bridge: Bridge

    async def connect(self) -> None:
        await self.resources.enter_async_context(self.bridge.opened())

    async def refresh(self) -> None:
        await self.bridge.update()
        self.devices = [Lamp(self.bridge, key) for key in self.bridge.lamps]


@pytest.fixture
def manifest(tmp_path: Path) -> Path:
    path = tmp_path / "reeve-plugin.json"
    factory = {"configurationSchema": [field("address", "Text")]}
    path.write_text(json.dumps({"declared": {"schemaVersion": 1, "factory": factory, "parts": {}}}))
    return path


class PollingTests(IsolatedAsyncioTestCase):
    path: Path
    log: pytest.LogCaptureFixture

    @pytest.fixture(autouse=True)
    def _with_fixtures(self, manifest: Path, caplog: pytest.LogCaptureFixture) -> None:
        self.path, self.log = manifest, caplog

    def setUp(self) -> None:
        self.bridge = bridge = Bridge()
        self.is_listening = asyncio.Event()
        self.plugins: list[Lamps] = []
        plugins = self.plugins

        class OfThisTest(Lamps):
            def __init__(self, host: reeve.Host, configuration: Mapping[str, Any]) -> None:
                super().__init__(host, configuration)
                self.bridge = bridge
                plugins.append(self)

        self.plugin = OfThisTest

    def harness(self) -> Harness:
        return Harness(self.plugin, self.path)

    async def test_the_start_has_the_first_refresh_and_reports_every_device(self) -> None:
        async with self.harness() as harness:
            await harness.create().start()
            assert harness.devices["hall"]["friendlyName"] == "Hall"
            assert harness.devices["hall"]["brightness"]["maxValue"] == 100
            assert harness.states["hall"]["isOn"] is False
            assert harness.states["attic"]["brightness"] == 80
            assert harness.online == {"hall": True, "attic": True}

    async def test_a_first_refresh_that_fails_fails_the_start_and_closes_what_was_opened(self) -> None:
        self.bridge.failure = reeve.PluginError("The bridge refused the password.")
        async with self.harness() as harness:
            lamps = harness.create()
            with pytest.raises(reeve.PluginError, match=r"^The bridge refused the password\.$"):
                await lamps.start()
            assert not self.bridge.is_open
            assert await lamps.call("health.get") == {"status": "Unknown"}
            await harness.advance(60)
            assert self.bridge.updates == 1

    async def test_a_start_that_is_given_up_closes_what_was_opened(self) -> None:
        self.bridge.may_answer.clear()
        async with self.harness() as harness:
            lamps = harness.create()
            starting = asyncio.create_task(lamps.start())
            await self.bridge.is_asked.wait()
            assert await lamps.call("health.get") == {"status": "Unknown"}
            starting.cancel()
            await asyncio.wait([starting])
            assert not self.bridge.is_open

    async def test_a_failure_takes_the_devices_offline_until_a_refresh_succeeds(self) -> None:
        async with self.harness() as harness:
            lamps = harness.create()
            await lamps.start()
            assert await lamps.call("health.get") == {"status": "Healthy"}

            self.bridge.failure = TimeoutError()
            await harness.advance(30)
            assert harness.online == {"hall": False, "attic": False}
            assert await lamps.call("health.get") == {"status": "Degraded", "message": "TimeoutError"}
            assert len(harness.asked("device.availability")) == 2

            self.bridge.failure = reeve.PluginError("The bridge restarts.")
            await harness.advance(10)
            assert await lamps.call("health.get") == {"status": "Degraded", "message": "The bridge restarts."}

            self.bridge.failure = None
            await harness.advance(10)
            assert harness.online == {"hall": True, "attic": True}
            assert await lamps.call("health.get") == {"status": "Healthy"}
        warnings = [record for record in self.log.records if record.levelno == logging.WARNING]
        assert [record.getMessage() for record in warnings] == ["The devices cannot be reached: TimeoutError"]

    async def test_values_that_make_no_state_are_a_failure_too(self) -> None:
        async with self.harness() as harness:
            lamps = harness.create()
            await lamps.start()
            del self.bridge.real["attic"]["level"]
            await harness.advance(10)
            assert harness.online == {"hall": False, "attic": False}
            assert await lamps.call("health.get") == {"status": "Degraded", "message": "KeyError: 'level'"}

    async def test_a_state_is_reported_when_it_changed_and_otherwise_every_five_minutes(self) -> None:
        async with self.harness() as harness:
            await harness.create().start()

            def reported() -> list[str]:
                return [request["sourceId"] for request in harness.asked("device.state")][2:]

            await harness.advance(90)
            assert self.bridge.updates == 10
            assert reported() == []
            self.bridge.real["hall"]["on"] = True
            await harness.advance(10)
            assert reported() == ["hall"]
            assert harness.states["hall"]["isOn"] is True
            await harness.advance(190)
            assert reported() == ["hall"]
            await harness.advance(10)
            assert reported() == ["hall", "attic"]
            await harness.advance(100)
            assert reported() == ["hall", "attic", "hall"]

    async def test_a_resync_describes_and_reports_again_what_is_known(self) -> None:
        async with self.harness() as harness:
            lamps = harness.create()
            await lamps.start()
            await lamps.call("input.resync")
            assert [len(harness.asked(name)) for name in ("device.discovered", "device.state")] == [4, 4]
            assert harness.online == {"hall": True, "attic": True}

            self.bridge.failure = TimeoutError()
            await harness.advance(10)
            await lamps.call("input.resync")
            assert [len(harness.asked(name)) for name in ("device.discovered", "device.state")] == [6, 4]
            assert harness.online == {"hall": False, "attic": False}
            assert self.bridge.updates == 2

    async def test_a_command_reaches_its_device_and_its_result_is_reported_at_once(self) -> None:
        async with self.harness() as harness:
            lamps = harness.create()
            await lamps.start()
            await lamps.command("hall", {"light.isOn": True, "light.brightness": 39.6})
            assert self.bridge.real["hall"] == {"on": True, "level": 40}
            assert (harness.states["hall"]["isOn"], harness.states["hall"]["brightness"]) == (True, 40)

    async def test_a_command_that_nobody_can_carry_out_is_refused(self) -> None:
        async with self.harness() as harness:
            lamps = harness.create()
            await lamps.start()
            with pytest.raises(
                reeve.PluginError, match=r"light\.transition cannot be set like this on Hall"
            ) as refused:
                await lamps.command("hall", {"light.transition": 2})
            assert refused.value.code == "NOT_SUPPORTED"
            request: InputCommandRequest = {"sourceId": "cellar", "command": {"deviceType": "Light", "values": []}}
            with pytest.raises(reeve.PluginError, match="There is no device 'cellar'") as refused:
                await lamps.call("input.command", request)
            assert refused.value.code == "INVALID_OPERATION"

    async def test_a_failure_of_the_library_in_a_command_is_a_text_for_people(self) -> None:
        async with self.harness() as harness:
            lamps = harness.create()
            await lamps.start()
            texts = {
                BridgeError("the bulb is loose"): "Hall did not take the command: the bulb is loose",
                BridgeError(): "Hall did not take the command.",
                KeyError("level"): "KeyError: 'level'",
            }
            for refusal, text in texts.items():
                self.bridge.refusal = refusal
                with pytest.raises(reeve.PluginError) as failed:
                    await lamps.command("hall", {"light.isOn": True})
                assert failed.value.message == text
            assert self.bridge.updates == 1

    async def test_a_device_has_time_to_settle_between_a_command_and_its_refresh(self) -> None:
        self.plugin.settle_time = 4
        async with self.harness() as harness:
            lamps = harness.create()
            await lamps.start()
            await harness.advance(8)
            assert self.bridge.updates == 1
            await lamps.command("hall", {"light.isOn": True})
            assert self.bridge.updates == 3
            assert harness.states["hall"]["isOn"] is True
            await harness.advance(7)
            assert self.bridge.updates == 3
            await harness.advance(1)
            assert self.bridge.updates == 4

    async def test_time_that_passes_while_a_command_is_carried_out_counts_once(self) -> None:
        self.plugin.settle_time = 4
        async with self.harness() as harness:
            lamps = harness.create()
            await lamps.start()
            self.bridge.may_answer.clear()
            self.bridge.is_asked.clear()
            command = asyncio.create_task(lamps.command("hall", {"light.isOn": True}))
            await self.bridge.is_asked.wait()
            await harness.advance(5)
            self.bridge.may_answer.set()
            await command
            await harness.advance(1)
            assert self.bridge.updates == 3

    async def test_a_command_that_is_given_up_does_not_end_the_polling(self) -> None:
        async with self.harness() as harness:
            lamps = harness.create()
            await lamps.start()
            self.bridge.may_answer.clear()
            self.bridge.is_asked.clear()
            command = asyncio.create_task(lamps.command("hall", {"light.isOn": True}))
            await self.bridge.is_asked.wait()
            command.cancel()
            await asyncio.wait([command])
            self.bridge.may_answer.set()
            assert harness.states["hall"]["isOn"] is False
            await harness.advance(10)
            assert harness.states["hall"]["isOn"] is True

    async def test_devices_come_go_and_change_their_name(self) -> None:
        async with self.harness() as harness:
            lamps = harness.create()
            await lamps.start()
            self.bridge.real["cellar"] = {"on": True, "level": 5}
            self.bridge.real["hall"]["name"] = "Entrance"
            attic = self.bridge.real.pop("attic")
            await harness.advance(10)
            assert harness.devices["hall"]["friendlyName"] == "Entrance"
            assert harness.states["cellar"]["brightness"] == 5
            assert harness.online == {"hall": True, "attic": False, "cellar": True}
            assert len(harness.asked("device.discovered")) == 4

            self.bridge.real["attic"] = attic
            await harness.advance(10)
            assert harness.online["attic"] is True

    async def test_one_device_can_be_offline_while_the_others_are_not(self) -> None:
        self.bridge.real["attic"]["online"] = False
        async with self.harness() as harness:
            lamps = harness.create()
            await lamps.start()
            assert harness.online == {"hall": True, "attic": False}
            assert "attic" not in harness.states
            assert await lamps.call("health.get") == {"status": "Healthy"}
            self.bridge.real["attic"]["online"] = True
            await harness.advance(10)
            assert harness.online == {"hall": True, "attic": True}

    async def test_a_library_that_pushes_reports_without_a_refresh(self) -> None:
        async with self.harness() as harness:
            await harness.create().start()
            [plugin] = self.plugins
            self.bridge.lamps["hall"]["on"] = True
            await plugin.report()
            assert harness.states["hall"]["isOn"] is True
            assert self.bridge.updates == 1

            self.bridge.failure = TimeoutError()
            await plugin.update()
            self.bridge.lamps["hall"]["on"] = False
            await plugin.report()
            assert harness.online == {"hall": False, "attic": False}

    async def test_a_plain_callback_starts_work_that_reports(self) -> None:
        async with self.harness() as harness:
            await harness.create().start()
            [plugin] = self.plugins
            self.bridge.lamps["hall"]["on"] = True
            plugin.run_in_background(plugin.report())
            await harness.until(lambda: harness.states["hall"]["isOn"])

    async def test_the_stop_waits_for_the_work_in_the_background_and_then_closes(self) -> None:
        async with self.harness() as harness:
            lamps = harness.create()
            await lamps.start()
            [plugin] = self.plugins
            ends: list[bool] = []
            listener = plugin.run_in_background(self.listen(ends))
            await self.is_listening.wait()
            await lamps.stop()
            assert ends == [True]
            assert listener.cancelled()

    async def test_a_start_that_fails_ends_the_work_in_the_background_before_it_closes(self) -> None:
        ends: list[bool] = []
        listen = self.listen

        class Listening(self.plugin):
            async def refresh(self) -> None:
                self.run_in_background(listen(ends))
                await is_listening.wait()
                await super().refresh()

        is_listening = self.is_listening
        self.plugin = Listening
        self.bridge.failure = TimeoutError()
        async with self.harness() as harness:
            with pytest.raises(reeve.PluginError, match="TimeoutError"):
                await harness.create().start()
            assert ends == [True]
            assert not self.bridge.is_open

    async def test_a_callback_while_the_instance_closes_starts_nothing(self) -> None:
        async with self.harness() as harness:
            lamps = harness.create()
            await lamps.start()
            [plugin] = self.plugins
            self.bridge.closed = lambda: plugin.run_in_background(plugin.update())
            await lamps.stop()
            await asyncio.sleep(0)
            assert self.bridge.updates == 1

    async def test_a_command_that_ends_after_the_stop_refreshes_and_reports_nothing(self) -> None:
        async with self.harness() as harness:
            lamps = harness.create()
            await lamps.start()
            [plugin] = self.plugins
            self.bridge.may_answer.clear()
            self.bridge.is_asked.clear()
            commands = [asyncio.create_task(lamps.command(name, {"light.isOn": True})) for name in ("hall", "hall")]
            await self.bridge.is_asked.wait()
            await lamps.stop()
            self.bridge.may_answer.set()
            await asyncio.gather(*commands)
            assert self.bridge.updates == 2
            await plugin.report()
            assert harness.states["hall"]["isOn"] is False
            assert harness.online == {"hall": True, "attic": True}

    async def test_a_refresh_that_fails_because_of_the_stop_is_no_trouble(self) -> None:
        async with self.harness() as harness:
            lamps = harness.create()
            await lamps.start()
            self.bridge.may_answer.clear()
            self.bridge.is_asked.clear()
            command = asyncio.create_task(lamps.command("hall", {"light.isOn": True}))
            await self.bridge.is_asked.wait()
            await lamps.stop()
            self.bridge.failure = RuntimeError("Session is closed")
            self.bridge.may_answer.set()
            await command
            assert harness.asked("device.availability") == []
            assert await lamps.call("health.get") == {"status": "Unknown"}
        assert not [record for record in self.log.records if record.levelno >= logging.WARNING]

    async def listen(self, ends: list[bool]) -> None:
        self.is_listening.set()
        try:
            await asyncio.Event().wait()
        finally:
            await asyncio.sleep(0)
            ends.append(self.bridge.is_open)

    async def test_a_report_that_reeve_refuses_is_made_again(self) -> None:
        async with self.harness() as harness:
            await harness.create().start()
            self.bridge.real["hall"]["on"] = True
            harness.answer("device.state", reeve.HostError("Reeve is busy."))
            await harness.advance(10)
            assert harness.states["hall"]["isOn"] is False
            harness.answer("device.state", {})
            await harness.advance(10)
            assert harness.states["hall"]["isOn"] is True

    async def test_the_stop_ends_the_polling_and_closes_what_was_opened(self) -> None:
        async with self.harness() as harness:
            lamps = harness.create()
            await lamps.start()
            assert self.bridge.is_open
            await lamps.stop()
            assert not self.bridge.is_open
            await harness.advance(60)
            assert self.bridge.updates == 1
            assert await lamps.call("health.get") == {"status": "Unknown"}

    async def test_a_plugin_can_use_the_names_that_the_class_has_for_itself(self) -> None:
        bridge = self.bridge

        class WithNamesOfItsOwn(Lamps):
            def __init__(self, host: reeve.Host, configuration: Mapping[str, Any]) -> None:
                super().__init__(host, configuration)
                self.bridge = bridge
                self._clock = "12:00"
                self._known: list[str] = []

            async def connect(self) -> None:
                await super().connect()
                self.resources.push_async_callback(self._close)

            async def refresh(self) -> None:
                await super().refresh()
                self._poll()

            def _poll(self) -> None:
                self._known.append(self._clock)

            async def _close(self) -> None:
                bridge.real["hall"]["readings"] = self._known

        async with Harness(WithNamesOfItsOwn, self.path) as harness:
            lamps = harness.create()
            await lamps.start()
            bridge.real["hall"]["on"] = True
            await harness.advance(10)
            assert harness.states["hall"]["isOn"] is True
            await lamps.call("input.resync")
            assert len(harness.asked("device.discovered")) == 4
            await lamps.stop()
            assert bridge.real["hall"]["readings"] == ["12:00", "12:00"]
            assert not bridge.is_open
            await harness.advance(60)
            assert bridge.updates == 2

    async def test_a_refresh_that_never_ends_fails_the_test_that_lets_time_pass(self) -> None:
        async with Harness(self.plugin, self.path, patience=0.05) as harness:
            await harness.create().start()
            self.bridge.may_answer.clear()
            with pytest.raises(AssertionError, match=r"did not finish a refresh within 0\.05 s"):
                await harness.advance(10)


def test_a_plugin_in_a_pool_polls_by_itself_until_it_is_stopped(pool_of: Callable[[str], Pool]) -> None:
    pool = pool_of("polling.py")
    pool.create()
    pool.tell("start", "1")
    for operation in ("device.discovered", "device.state", "device.state", "device.state"):
        asked = pool.wait("asked")
        assert asked[2:4] == ("1", operation)
        pool.tell("answer", asked.name, "{}")
    pool.wait("ok", "start")
    pool.tell("stop", "1")
    pool.wait("ok", "stop")


def test_work_in_the_background_belongs_to_its_instance_whoever_calls_back(pool_of: Callable[[str], Pool]) -> None:
    pool = pool_of("radio.py")
    for instance in ("1", "2"):
        pool.create(instance)
        pool.tell("start", instance)
        pool.wait("ok", "start")
    pool.call("call", "1", "input.resync")
    for instance in ("1", "2"):
        assert pool.wait("log", instance)[2:4] == ("info", "radio: heard a frame")
        failure = pool.wait("log", instance)
        assert failure.first == "error"
        assert failure.second.startswith("reeve.polling: Work in the background failed\nTraceback")
        assert failure.second.endswith("ValueError: the frame is cut off")
