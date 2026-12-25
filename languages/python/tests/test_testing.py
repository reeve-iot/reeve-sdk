import asyncio
import json
import sys
from collections.abc import Awaitable, Callable, Mapping
from pathlib import Path
from typing import Any, ClassVar
from unittest import IsolatedAsyncioTestCase

import pytest
from conftest import field

import reeve
from reeve.records import (
    ConfigFlowStep,
    DiscoveredLightDevice,
    DiscoveredToggleFeature,
    Empty,
    HealthReport,
    InputCommandRequest,
    LightDevice,
    NativePluginFacts,
)
from reeve.testing import Harness

SWITCH: DiscoveredToggleFeature = {"stateKey": "on", "displayName": "Power", "isControllable": True}
ID = "0f8fad5b-d9cb-469f-a165-70867728950e"
SUBSCRIPTION = {"subscriptionId": ID, "subscriber": "alerts"}
BLOCK: Mapping[str, object] = {
    "blockTypeId": "lamp.sum",
    "inputs": {},
    "executionId": ID,
    "userId": ID,
    "declaredOutputs": [],
    "hostTime": "2026-01-31T12:00:00Z",
}


class Lamp(reeve.Plugin):
    is_on = False

    async def start(self) -> None:
        device: DiscoveredLightDevice = {
            "deviceKind": "light",
            "sourceId": "lamp",
            "friendlyName": "Lamp",
            "state": SWITCH,
        }
        await self.host.device_discovered({"device": device})
        await self.report()

    async def input_command(self, host: reeve.Host, request: InputCommandRequest) -> None:
        for value in request["command"]["values"]:
            if value["key"] != "light.isOn":
                raise reeve.PluginError(f"{value['key']} cannot be set", "NOT_SUPPORTED", {"key": value["key"]})
            self.is_on = value.get("boolValue") is True
        await self.report()

    async def report(self) -> None:
        state: LightDevice = {
            "type": "Light",
            "sourceId": "lamp",
            "friendlyName": "Lamp",
            "online": True,
            "isOn": self.is_on,
        }
        await self.host.device_state({"sourceId": "lamp", "state": state})


type Work = Callable[[Any], Awaitable[object]]


def plugin(facts: NativePluginFacts | None = None, /, start: Work | None = None, **answers: Work) -> type[reeve.Plugin]:
    def method(name: str, work: Work) -> object:
        of_the_type = isinstance(vars(reeve.Plugin.__mro__[1]).get(name), classmethod)

        async def answer(owner: Any, *arguments: Any) -> object:
            return await work(arguments[-2] if arguments else owner)

        return classmethod(answer) if of_the_type else answer

    works = answers if start is None else answers | {"start": start}
    return type("Made", (reeve.Plugin,), {"facts": facts or {}} | {name: method(name, w) for name, w in works.items()})


async def nothing(_: Any) -> None:
    pass


def asks(operation: str, request: Mapping[str, object] | None = None) -> Work:
    async def work(host: Any) -> object:
        return await (host.host if isinstance(host, reeve.Plugin) else host).call(operation, request)

    return work


@pytest.fixture
def manifest(tmp_path: Path) -> Callable[..., Path]:
    def write(supports_config_flow: bool = False, **parts: object) -> Path:
        fields = [
            field("address", "Text"),
            {**field("port", "Integer"), "required": True, "defaultValue": "80"},
            {**field("name", "Text"), "defaultValue": "Lamp"},
            field("secure", "Boolean"),
        ]
        factory = {"configurationSchema": fields, "supportsConfigFlow": supports_config_flow}
        path = tmp_path / "reeve-plugin.json"
        path.write_text(json.dumps({"declared": {"schemaVersion": 1, "factory": factory, "parts": parts}}))
        return path

    return write


class HarnessTests(IsolatedAsyncioTestCase):
    path: Path

    @pytest.fixture(autouse=True)
    def _with_manifest(self, manifest: Callable[..., Path]) -> None:
        self.path = manifest()

    def harness(self, tested: type[reeve.Plugin] = Lamp, patience: float = 10) -> Harness:
        return Harness(tested, self.path, patience=patience)

    async def test_a_lamp_is_found_and_switched(self) -> None:
        async with self.harness() as harness:
            lamp = harness.create(address="192.0.2.1")
            await lamp.start()
            assert harness.devices["lamp"]["friendlyName"] == "Lamp"
            assert harness.states["lamp"]["isOn"] is False
            await lamp.command("lamp", {"light.isOn": True})
            assert harness.states["lamp"]["isOn"] is True
            assert [request["state"]["isOn"] for request in harness.asked("device.state")] == [False, True]

    async def test_the_configuration_arrives_as_reeve_hands_it_over(self) -> None:
        seen: list[Mapping[str, Any]] = []

        async def look(made: reeve.Plugin) -> None:
            seen.append(made.configuration)

        async with self.harness(plugin(start=look)) as harness:
            await harness.create(address="192.0.2.1", secure=True, token="0123").start()
            await harness.create(port=8080, address=None).start()
        assert seen == [
            {"address": "192.0.2.1", "port": 80, "name": None, "secure": True, "token": "0123"},
            {"address": None, "port": 8080, "name": None, "secure": None},
        ]

    async def test_a_failure_has_what_reeve_would_get_and_its_cause(self) -> None:
        async def fail(_: Any) -> None:
            raise LookupError("no lamp lives there")

        async with self.harness(plugin(start=fail, input_resync=nothing)) as harness:
            with pytest.raises(reeve.PluginError, match="LookupError: no lamp lives there") as failed:
                await harness.create().start()
            assert failed.value.code == "FAILED"
            assert isinstance(failed.value.__cause__, LookupError)
            with pytest.raises(reeve.PluginError, match=r"The configuration field 'port' is not a whole number."):
                await harness.create(port="many").start()

    async def test_a_plugin_error_keeps_its_code_and_details(self) -> None:
        async with self.harness() as harness:
            lamp = harness.create()
            await lamp.start()
            with pytest.raises(reeve.PluginError, match=r"light.effect cannot be set") as failed:
                await lamp.command("lamp", {"light.effect": {"kind": "OpenEnum", "textValue": "rainbow"}})
            assert (failed.value.code, failed.value.details) == ("NOT_SUPPORTED", {"key": "light.effect"})

    async def test_reeve_answers_as_told(self) -> None:
        def get(request: Any) -> Mapping[str, object]:
            if request["key"] == "secret":
                raise reeve.HostError("Not allowed.", "PERMISSION_DENIED", {"permission": "cache"})
            return {"value": f"the {request['key']}"}

        async def read(host: reeve.Host) -> HealthReport:
            brightness = (await host.cache_get({"key": "brightness"})).get("value")
            try:
                await host.cache_get({"key": "secret"})
            except reeve.HostError as error:
                return {"status": "Degraded", "message": f"{brightness}, {error.code}"}
            return {"status": "Healthy"}

        async with self.harness(plugin(health_get=read)) as harness:
            harness.answer("cache.get", get)
            assert await harness.create().call("health.get") == {
                "status": "Degraded",
                "message": "the brightness, PERMISSION_DENIED",
            }
            harness.answer("cache.get", {})
            assert (await harness.create().call("health.get"))["status"] == "Healthy"
            harness.answer("cache.get", reeve.HostError("Reeve is away.", "TIMEOUT"))
            with pytest.raises(reeve.PluginError, match=r"Reeve is away.") as failed:
                await harness.create().call("health.get")
            assert failed.value.code == "TIMEOUT"

    async def test_a_question_without_an_answer_fails_the_test(self) -> None:
        with pytest.raises(AssertionError, match=r"asked for 'scenes.list', and the test has no answer"):
            async with self.harness(plugin(input_resync=careless("scenes.list"))) as harness:
                await harness.create().call("input.resync")

    async def test_a_wrong_answer_of_the_test_is_refused(self) -> None:
        with pytest.raises(AssertionError, match=r"answer of the test to 'scenes.list' is wrong: 'scenes' is missing"):
            async with self.harness(plugin(input_resync=careless("scenes.list"))) as harness:
                with pytest.raises(ValueError, match="'scenes' is 1, not a list"):
                    harness.answer("scenes.list", {"scenes": 1})
                harness.answer("scenes.list", lambda _: {})
                await harness.create().call("input.resync")

    async def test_a_wrong_record_of_the_plugin_fails_the_test_even_when_it_goes_on(self) -> None:
        message = "The request of device.availability cannot be read: 'online' is missing."
        with pytest.raises(AssertionError, match=message) as failed:
            async with self.harness(plugin(start=careless("device.availability", {"sourceId": "lamp"}))) as harness:
                await harness.create().start()
        assert isinstance(failed.value.__cause__, reeve.HostError)
        assert failed.value.__cause__.code == "INVALID_JSON"

    async def test_a_wrong_record_is_noted_on_the_failure_of_the_test(self) -> None:
        with pytest.raises(KeyError) as failed:
            async with self.harness(plugin(start=careless("device.state"))) as harness:
                await harness.create().start()
                harness.states["lamp"]
        assert failed.value.__notes__ == ["The request of device.state cannot be read: 'sourceId' is missing."]

    async def test_a_wrong_answer_of_the_plugin_is_refused(self) -> None:
        async def fine(_: Any) -> object:
            return {"status": "Fine"}

        async with self.harness(plugin(health_get=fine)) as harness:
            with pytest.raises(reeve.HostError, match=r"The plugin's answer to health.get cannot be read: 'status'"):
                await harness.create().call("health.get")

    async def test_a_wrong_request_of_the_test_is_refused(self) -> None:
        async with self.harness() as harness:
            lamp = harness.create()
            await lamp.start()
            with pytest.raises(ValueError, match="'command' is missing"):
                await lamp.call("input.command", {"sourceId": "lamp"})
            with pytest.raises(ValueError, match="no device 'desk'"):
                await lamp.command("desk", {"light.isOn": True})
            with pytest.raises(ValueError, match="needs its kind"):
                await lamp.command("lamp", {"light.effect": "rainbow"})
            for wrong in [lambda: harness.asked("device.sate"), lambda: harness.answer("health.get", {})]:
                with pytest.raises(ValueError, match="is not an operation that a plugin asks"):
                    wrong()

    async def test_operations_are_asked_where_reeve_asks_them(self) -> None:
        async with self.harness(plugin(config_flow_ended=nothing, input_resync=nothing)) as harness:
            with pytest.raises(ValueError, match="Use the call of the Harness"):
                await harness.create().call("config_flow.ended")
            with pytest.raises(ValueError, match="Use the call of the Instance"):
                await harness.call("input.resync")
            with pytest.raises(reeve.HostError, match=r"The plugin does not answer health.get.") as refused:
                await harness.create().call("health.get")
            assert refused.value.code == "NOT_SUPPORTED"

    async def test_a_method_that_cannot_answer_its_operation_is_refused(self) -> None:
        async def answer(*_: Any) -> None: ...

        def view_build(_: Any) -> None: ...

        methods = {
            "view_build answers the operation 'view.build', so it has to be a coroutine": {"view_build": view_build},
            "block_execute answers the operation 'block.execute', so it has to be a class method": {
                "block_execute": answer
            },
            "sum answers the operation 'block.execute', so it has to be a class method": {
                "sum": staticmethod(reeve.operation("block.execute")(answer))
            },
        }
        for message, method in methods.items():
            with pytest.raises(TypeError, match=message):
                self.harness(type("Made", (reeve.Plugin,), method))

    async def test_an_exit_of_the_plugin_is_a_failure_of_its_call(self) -> None:
        async def leave(_: Any) -> None:
            sys.exit(3)

        async with self.harness(plugin(start=leave, input_resync=leave)) as harness:
            with pytest.raises(reeve.PluginError, match=r"The plugin called sys\.exit\(3\)"):
                await harness.create().start()
            with pytest.raises(reeve.PluginError, match=r"The plugin called sys\.exit\(3\)"):
                await harness.create().call("input.resync")

    async def test_a_command_has_the_kind_of_its_values(self) -> None:
        commands: list[Any] = []

        class Vacuum(Lamp):
            async def input_command(self, host: reeve.Host, request: InputCommandRequest) -> None:
                commands.append(request["command"])

        async with self.harness(Vacuum) as harness:
            lamp = harness.create()
            await lamp.start()
            await lamp.command("lamp", {"a": True, "b": 4, "c": ["hall"], "d": {"red": 1, "green": 2, "blue": 3}})
            await lamp.command("lamp", {"e": {"kind": "Enum", "tokenValue": "heat"}})
        assert commands[0] == {
            "deviceType": "Light",
            "values": [
                {"key": "a", "kind": "Toggle", "boolValue": True},
                {"key": "b", "kind": "Number", "numberValue": 4},
                {"key": "c", "kind": "TokenSet", "tokensValue": ["hall"]},
                {"key": "d", "kind": "Color", "colorValue": {"red": 1, "green": 2, "blue": 3}},
            ],
        }
        assert commands[1]["values"] == [{"key": "e", "kind": "Enum", "tokenValue": "heat"}]

    async def test_a_device_is_reachable_until_the_plugin_says_otherwise(self) -> None:
        class Device(Lamp):
            async def start(self) -> None:
                await self.report()

            async def input_resync(self, host: reeve.Host, request: Empty) -> None:
                await super().start()

            async def health_get(self, host: reeve.Host, request: Empty) -> HealthReport:
                await host.device_availability({"sourceId": "lamp", "online": False})
                return {"status": "Degraded"}

            async def stop(self) -> None:
                await self.host.device_removed({"sourceId": "lamp"})

        async with self.harness(Device) as harness:
            lamp = harness.create()
            await lamp.start()
            assert (harness.states, harness.online) == ({}, {})
            await lamp.call("input.resync")
            assert harness.online == {"lamp": True}
            await lamp.call("health.get")
            assert harness.online == {"lamp": False}
            assert harness.states["lamp"]["online"] is True
            await lamp.call("input.resync")
            assert harness.online == {"lamp": True}
            await lamp.stop()
            assert (harness.devices, harness.states, harness.online) == ({}, {}, {})

    async def test_the_end_stops_what_has_started_once(self) -> None:
        stopped: list[str] = []

        class Counted(reeve.Plugin):
            async def start(self) -> None:
                if self.configuration["address"] is None:
                    raise reeve.PluginError("There is no address.")

            async def stop(self) -> None:
                stopped.append(self.configuration["address"])

        async with self.harness(Counted) as harness:
            kitchen, hall, nowhere = harness.create(address="a"), harness.create(address="b"), harness.create()
            await kitchen.start()
            await hall.start()
            await kitchen.stop()
            await kitchen.stop()
            with pytest.raises(reeve.PluginError):
                await nowhere.start()
            await nowhere.stop()
        assert stopped == ["a", "b"]

    async def test_a_stop_that_fails_at_the_end_fails_the_test(self) -> None:
        async def fail(_: Any) -> None:
            raise RuntimeError("the lamp clings")

        with pytest.raises(reeve.PluginError, match="RuntimeError: the lamp clings"):
            async with self.harness(plugin(stop=fail)) as harness:
                await harness.create().start()

    async def test_the_test_waits_for_what_the_plugin_does_by_itself(self) -> None:
        pressed = asyncio.Event()

        class Pushed(Lamp):
            async def start(self) -> None:
                await super().start()
                self.waiting = asyncio.create_task(self.wait())

            async def wait(self) -> None:
                await pressed.wait()
                self.is_on = True
                await self.report()

        async with self.harness(Pushed) as harness:
            await harness.create().start()
            pressed.set()
            await harness.until(lambda: harness.states["lamp"]["isOn"])

    async def test_a_wait_and_a_call_have_an_end(self) -> None:
        async def hang(_: Any) -> None:
            await asyncio.Event().wait()

        async with self.harness(plugin(start=hang), patience=0.01) as harness:
            with pytest.raises(AssertionError, match=r"did not hold within 0.01 s. The plugin asked for nothing."):
                await harness.until(lambda: False)
            with pytest.raises(AssertionError, match=r"The plugin did not answer 'start' within 0.01 s."):
                await harness.create().start()

    async def test_a_call_is_given_up_with_the_task_that_waits_for_it(self) -> None:
        began, ended = asyncio.Event(), asyncio.Event()

        async def hang(_: Any) -> None:
            began.set()
            try:
                await asyncio.Event().wait()
            finally:
                ended.set()

        async with self.harness(plugin(input_resync=hang)) as harness:
            call = asyncio.create_task(harness.create().call("input.resync"))
            await began.wait()
            call.cancel()
            with pytest.raises(asyncio.CancelledError):
                await call
            assert ended.is_set()

    async def test_the_host_of_a_call_ends_with_it_and_that_of_an_instance_with_the_test(self) -> None:
        kept: list[reeve.Host] = []

        async def keep(host: reeve.Host) -> None:
            kept.append(host)

        class Keeping(reeve.Plugin):
            async def start(self) -> None:
                kept.append(self.host)

            async def input_resync(self, host: reeve.Host, request: Empty) -> None:
                kept.append(host)

        async with self.harness(Keeping) as harness:
            instance = harness.create()
            await instance.start()
            await instance.call("input.resync")
            await kept[0].device_removed({"sourceId": "lamp"})
            await refused(kept[1], "device.removed", "INVALID_STATE", "The reeve_host is no longer alive.")
        await refused(kept[0], "device.removed", "INVALID_STATE", "The reeve_host is no longer alive.")

        alerts = plugin(alert_subscribe=keep, alert_deliver=nothing, alert_unsubscribe=nothing)
        async with self.harness(alerts) as harness:
            await harness.call("alert.subscribe", SUBSCRIPTION)
            await kept[2].call("devices.metadata.get", {"deviceId": ID})
            await harness.call("alert.unsubscribe", SUBSCRIPTION)
            await refused(kept[2], "device.removed", "INVALID_STATE", "The reeve_host is no longer alive.")


def careless(operation: str, request: Mapping[str, object] | None = None) -> Work:
    async def work(host: Any) -> None:
        try:
            await asks(operation, request)(host)
        except Exception:
            return

    return work


async def refused(host: reeve.Host, operation: str, code: str, message: str) -> None:
    with pytest.raises(reeve.HostError) as failed:
        await host.call(operation)
    assert (failed.value.code, failed.value.message) == (code, message)


FLOW: ConfigFlowStep = {"id": "address", "title": "Address", "mode": "Form"}


@pytest.mark.parametrize(
    ("within", "operation", "code", "message"),
    [
        (
            "input.resync",
            "devices.fly",
            "OPERATION_UNKNOWN",
            "This version of Reeve does not know the operation 'devices.fly'.",
        ),
        (
            "input.resync",
            "health.get",
            "OPERATION_UNKNOWN",
            "This version of Reeve does not know the operation 'health.get'.",
        ),
        ("input.resync", "script.clock", "WRONG_SCOPE", "The operation script.clock cannot be used for an instance."),
        (
            "config_flow.ended",
            "connection.release",
            "WRONG_SCOPE",
            "The operation connection.release cannot be used for the plugin type.",
        ),
        (
            "block.execute",
            "issue.raise",
            "WRONG_SCOPE",
            "The operation issue.raise cannot be used for a run of a block.",
        ),
        (
            "config_flow.ended",
            "device.removed",
            "WRONG_SCOPE",
            "The operation device.removed needs an instance. Without one only a repair flow can use it.",
        ),
        (
            "config_flow.ended",
            "host.info",
            "INVALID_OPERATION",
            "The start and the end of a flow have no access to the host. Ask it while a step is answered.",
        ),
        (
            "config_flow.ended",
            "devices.list",
            "SERVICE_UNAVAILABLE",
            "The service 'devices.read' does not exist for this plugin.",
        ),
        (
            "input.resync",
            "devices.feed.subscribe",
            "INVALID_OPERATION",
            "The plugin does not answer 'feed.event', so it cannot subscribe to a feed.",
        ),
        (
            "input.resync",
            "health.report",
            "INVALID_OPERATION",
            "The plugin answers 'health.get', so Reeve asks it for its health and takes no report.",
        ),
    ],
)
def test_reeve_refuses_what_the_plugin_may_not_ask(
    manifest: Callable[..., Path], within: str, operation: str, code: str, message: str
) -> None:
    requests: Mapping[str, Mapping[str, object]] = {
        "connection.release": {"resourceId": "lamp"},
        "device.removed": {"sourceId": "lamp"},
        "devices.feed.subscribe": {"feed": "State"},
        "health.report": {"status": "Healthy"},
        "config_flow.ended": {"flowId": "1", "reason": "Aborted"},
        "block.execute": BLOCK,
    }
    asking = asks(operation, requests.get(operation))
    answers = {within.replace(".", "_"): asking, "health_get": nothing}

    async def ask() -> None:
        async with Harness(plugin(**answers), manifest()) as harness:
            asked = harness.create() if within == "input.resync" else harness
            await asked.call(within, requests.get(within))

    with pytest.raises(reeve.PluginError) as failed:
        asyncio.run(ask())
    assert (failed.value.code, failed.value.message) == (code, message)


class Unknown(reeve.Plugin):
    @reeve.operation("lamp.fly")
    async def fly(self, host: reeve.Host, request: object) -> None:
        raise NotImplementedError


class WrongFacts(reeve.Plugin):
    facts: ClassVar[Any] = {"repairFlowIds": "lamp"}


REFUSED: list[tuple[type[reeve.Plugin], Mapping[str, object], str]] = [
    (
        Unknown,
        {},
        "The plugin answers the operation 'lamp.fly', which this version of Reeve does not know.",
    ),
    (
        plugin(drain_restore=nothing),
        {},
        "The plugin answers 'drain.restore', but not the operation 'drain.capture', which belongs to it.",
    ),
    (
        plugin(action_flow_start=nothing, action_flow_submit=nothing),
        {},
        "The plugin declares actions, but does not answer the operation 'menu.get'.",
    ),
    (
        plugin(discovery_scan=nothing),
        {},
        "The plugin answers discovery.scan, but its facts do not name 'discoveryProviderType'.",
    ),
    (
        plugin({"repairFlowIds": ["address"]}, repair_flow_start=nothing),
        {},
        "The plugin declares repair flows, but does not answer the operation 'repair_flow.submit'.",
    ),
    (
        plugin(repair_flow_start=nothing, repair_flow_submit=nothing),
        {},
        "The plugin answers 'repair_flow.start', but its facts name no 'repairFlowIds'.",
    ),
    (
        Lamp,
        {"blocks": [{}]},
        "The plugin declares workflow blocks, but does not answer the operation 'block.execute'.",
    ),
    (
        Lamp,
        {"alertSubscribers": [{}]},
        "The plugin declares alert subscribers, but does not answer the operation 'alert.subscribe'.",
    ),
    (
        plugin(config_flow_start=nothing),
        {"supports_config_flow": True},
        "The plugin declares a config flow, but does not answer the operation 'config_flow.submit'.",
    ),
]


@pytest.mark.parametrize(("tested", "declared", "message"), REFUSED)
def test_a_plugin_that_does_not_fit_together_is_refused(
    manifest: Callable[..., Path], tested: type[reeve.Plugin], declared: Mapping[str, Any], message: str
) -> None:
    with pytest.raises(reeve.HostError) as failed:
        Harness(tested, manifest(**declared))
    assert (failed.value.code, failed.value.message) == ("INVALID_OPERATION", message)


def test_facts_that_are_wrong_are_refused(manifest: Callable[..., Path]) -> None:
    with pytest.raises(reeve.HostError, match="facts_json cannot be read: 'repairFlowIds' is") as failed:
        Harness(WrongFacts, manifest())
    assert failed.value.code == "INVALID_JSON"


def test_a_repair_flow_can_report_a_device_without_an_instance(manifest: Callable[..., Path]) -> None:
    async def repair(host: reeve.Host) -> object:
        await host.device_removed({"sourceId": "lamp"})
        return {"kind": "Finish"}

    async def start(_: Any) -> ConfigFlowStep:
        return FLOW

    tested = plugin({"repairFlowIds": ["address"]}, repair_flow_start=start, repair_flow_submit=repair)

    async def scenario() -> None:
        async with Harness(tested, manifest()) as harness:
            assert await harness.call("repair_flow.start", {"repairFlowId": "address"}) == FLOW
            assert await harness.create().call("repair_flow.start", {"repairFlowId": "address"}) == FLOW
            submitted: Mapping[str, object] = {
                "repairFlowId": "address",
                "flowId": "1",
                "userId": ID,
                "pluginInstanceId": ID,
                "issueId": ID,
                "stepId": "address",
                "answers": {},
                "priorStepAnswers": {},
            }
            assert await harness.call("repair_flow.submit", submitted) == {"kind": "Finish"}
            assert harness.asked("device.removed") == [{"sourceId": "lamp"}]

    asyncio.run(scenario())


def test_a_block_fails_with_the_details_of_its_contract(manifest: Callable[..., Path]) -> None:
    async def scenario(details: Mapping[str, object]) -> None:
        async def execute(_: Any) -> None:
            raise reeve.PluginError("The sum is too large.", details=details)

        async with Harness(plugin(block_execute=execute), manifest(blocks=[{}])) as harness:
            await harness.call("block.execute", BLOCK)

    with pytest.raises(reeve.PluginError) as failed:
        asyncio.run(scenario({"kind": "Coded", "workflowCode": "too-large"}))
    assert failed.value.details == {"kind": "Coded", "workflowCode": "too-large"}
    with pytest.raises(reeve.HostError, match=r"What block.execute failed with cannot be read: 'kind' is"):
        asyncio.run(scenario({"kind": "Code"}))
