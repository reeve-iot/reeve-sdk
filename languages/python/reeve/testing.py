"""A Reeve for the tests of a plugin.

`Harness` makes the plugin from its class and its manifest, asks it what Reeve would ask, answers what it asks and keeps
what it reported. No pool and no library is needed, and the plugin runs on the event loop of the test:

    from reeve.testing import Harness


    async def test_the_lamp_is_switched_on():
        async with Harness(Lamp, "reeve-plugin.json") as reeve:
            lamp = reeve.create(address="192.0.2.10")
            await lamp.start()
            await lamp.command("lamp", {"light.isOn": True})
            assert reeve.states["lamp"]["isOn"] is True

It goes by the rules of the real one. Each record, in both directions, is checked against the contract of this version
of the package; what Reeve refuses, such as an operation it does not know or one that does not go with the kind of its
`Host`, is refused with the same code and text; and a plugin whose operations do not fit together cannot be made.
"""

import asyncio
import contextvars
import json
from collections.abc import Callable, Coroutine, Mapping, Sequence
from os import PathLike
from pathlib import Path
from types import TracebackType
from typing import Any, Self

from ._clock import ManualClock, clock
from ._configuration import declared_fields
from ._contract import ERROR_DETAILS, FACTS, OPERATIONS, Mismatch, Schema, check
from ._dispatch import Dispatcher, answer_of
from ._dispatch import Instance as PluginInstance
from ._errors import HostError, PluginError
from ._host import Host
from ._json import json_of
from ._plugin import Plugin
from ._rules import refuse_answer, refuse_plugin, refuse_scope, refuse_use

__all__ = ["Answer", "Harness", "Instance", "Value"]

type Answer = Mapping[str, object] | HostError | Callable[[Any], Mapping[str, object] | None]
"""What Reeve answers: a record, a failure, or a function that gets the request and returns or raises one of them."""

type Value = bool | float | Sequence[str] | Mapping[str, object]
"""A value of a command, see `Instance.command`."""


class Harness:
    """Plays Reeve for one plugin. Use it with `async with`.

    `plugin` is the class that `reeve.run` gets and `manifest` the path of `reeve-plugin.json`. A plugin that Reeve
    would not run is refused with a `HostError`.

    The end of the block stops the instances that were started. It fails the test when a record did not fit the contract
    or the plugin asked for something that the test has no answer to, even if the plugin went on after it.

    `patience` is how many seconds the plugin has for each answer, and `until` for its condition.
    """

    devices: Mapping[str, dict[str, Any]]
    """The devices the plugin has reported and not removed, by source id, as `device.discovered` described them."""

    states: Mapping[str, dict[str, Any]]
    """The newest `state` of each of these devices. As in Reeve, a state that comes before its device is lost."""

    online: Mapping[str, bool]
    """Whether each of these devices is reachable. A description or a state makes it so, whatever the member `online` of
    the state says, and only `device.availability` changes it back.
    """

    def __init__(self, plugin: type[Plugin], manifest: str | PathLike[str], *, patience: float = 10) -> None:
        self._reeve = reeve = _Reeve(plugin, json.loads(Path(manifest).read_bytes()), patience)
        self.devices, self.states, self.online = reeve.devices, reeve.states, reeve.online

    async def __aenter__(self) -> Self:
        return self

    async def __aexit__(
        self, kind: type[BaseException] | None, error: BaseException | None, trace: TracebackType | None
    ) -> None:
        await self._reeve.end(error)

    def create(self, /, **configuration: object) -> "Instance":
        """Makes an instance with these fields of the configuration.

        They are Python values and reach the plugin as Reeve hands them over: a field that is left out or `None` is
        empty, or has its default when the manifest requires it.
        """
        return Instance(self._reeve, configuration)

    async def call(self, operation: str, request: Mapping[str, object] | None = None) -> Any:
        """Asks the plugin for an operation without an instance, such as `config_flow.start` or `block.execute`.

        Returns the answer or raises the failure like `Instance.call`.
        """
        return await self._reeve.call(None, operation, request)

    def answer(self, operation: str, answer: Answer) -> None:
        """Says what Reeve answers from now on when the plugin asks for the operation.

        Without it the answer is empty, which is right for every report. A function is asked each time.
        """
        self._reeve.set_answer(operation, answer)

    def asked(self, operation: str) -> list[Any]:
        """The requests the plugin has made with an operation of Reeve so far, the oldest first."""
        return self._reeve.requests(operation)

    async def until(self, condition: Callable[[], object]) -> None:
        """Waits until the condition holds. It is looked at now and whenever the plugin has asked Reeve for something.

        This is for what the plugin does by itself, such as a state it reports after a message of the device.
        """
        await self._reeve.until(condition)

    async def advance(self, seconds: float) -> None:
        """Lets this time pass for the instances of `reeve.polling`, whose clock stands still otherwise.

        They refresh as often as they would in that time, and are done with it when this returns. Nothing else goes by
        this clock, such as `asyncio.sleep` or the time limits of a library.

        Only a command to a plugin with a `settle_time` moves it on by itself, by that time.
        """
        await self._reeve.advance(seconds)


class Instance:
    """An instance of the plugin under test. `Harness.create` makes it.

    A failure of the plugin is a `PluginError` with the code, the text and the details that Reeve would get, and the
    exception behind it is its `__cause__`. A plugin that does not answer in time fails the test. To give a call up as
    Reeve does, cancel the task that waits for it.
    """

    def __init__(self, reeve: "_Reeve", configuration: Mapping[str, object]) -> None:
        self._reeve = reeve
        self._instance = reeve.create(configuration)

    async def start(self) -> None:
        """Starts the instance."""
        await self._reeve.start(self._instance)

    async def stop(self) -> None:
        """Stops the instance. Like Reeve, it asks the plugin only when the instance has started and was not stopped."""
        await self._reeve.stop(self._instance)

    async def call(self, operation: str, request: Mapping[str, object] | None = None) -> Any:
        """Asks the instance for an operation by its name and returns the answer, `{}` for an empty one."""
        return await self._reeve.call(self._instance, operation, request)

    async def command(self, source_id: str, values: Mapping[str, Value]) -> None:
        """Sends a command to a device that the plugin has reported, with `input.command`.

        `values` has a value for each key: a `bool` is a `Toggle`, a number a `Number`, a list of tokens a `TokenSet`
        and a `ColorValue` a `Color`. Text has several kinds, so it says its own, as in
        `{"climate.mode": {"kind": "Enum", "tokenValue": "heat"}}` or
        `{"light.effect": {"kind": "OpenEnum", "textValue": "rainbow"}}`.
        """
        command = {"deviceType": self._reeve.type_of(source_id), "values": [_sent(*value) for value in values.items()]}
        await self.call("input.command", {"sourceId": source_id, "command": command})


class _Reeve:
    def __init__(self, plugin: type[Plugin], manifest: Mapping[str, Any], patience: float) -> None:
        self.devices: dict[str, dict[str, Any]] = {}
        self.states: dict[str, dict[str, Any]] = {}
        self.online: dict[str, bool] = {}
        self._defaults = _defaults(manifest["declared"]["factory"] or {})
        self._dispatcher = Dispatcher(plugin, declared_fields(manifest))
        self._patience = patience
        self._answers: dict[str, Answer] = {}
        self._asked: list[tuple[str, Any]] = []
        self._asked_more = asyncio.Event()
        self._started: list[PluginInstance] = []
        self._subscriptions: dict[str, _Caller] = {}
        self._mistakes: list[Exception] = []
        self._has_ended = False
        self._clock = ManualClock()
        facts = _read(FACTS, _copy(plugin.facts), "facts_json")
        refuse_plugin(self._dispatcher.operations, facts, manifest["declared"])

    def create(self, configuration: Mapping[str, object]) -> PluginInstance:
        given = {name: _text(value) for name, value in configuration.items() if value is not None}
        return self._dispatcher.create(Host(_Caller(self, "instance").ask), json_of(self._defaults | given))

    async def start(self, instance: PluginInstance) -> None:
        await self._run("start", instance.start())
        self._started.append(instance)

    async def stop(self, instance: PluginInstance) -> None:
        if instance in self._started:
            self._started.remove(instance)
            await self._run("stop", instance.stop())

    async def end(self, error: BaseException | None) -> None:
        for instance in list(self._started):
            try:
                await self.stop(instance)
            except (AssertionError, PluginError):
                if error is None:
                    raise
        self._has_ended = True
        texts = [str(mistake) or repr(mistake) for mistake in self._mistakes]
        if error is not None:
            for text in texts:
                if text not in str(error):
                    error.add_note(text)
        elif texts:
            raise AssertionError("\n".join(texts)) from self._mistakes[0]

    async def call(self, instance: PluginInstance | None, operation: str, request: Mapping[str, object] | None) -> Any:
        if operation not in self._dispatcher.operations:
            raise HostError(f"The plugin does not answer {operation}.", "NOT_SUPPORTED")
        contract = OPERATIONS[operation]
        caller = _Caller(self, _scope(operation, instance is not None), operation)
        content = _copy(request or {})
        try:
            check(contract["request"], content)
        except Mismatch as mismatch:
            raise ValueError(f"The request of the test for '{operation}' is wrong: {mismatch}") from None
        work = self._dispatcher.answer(instance, Host(caller.ask), operation, json_of(content))
        try:
            answer = await self._run(operation, work)
        except PluginError as failure:
            if failure.details is not None:
                details = _copy(failure.details)
                failure.details = _read(contract.get("errorDetails", {}), details, f"What {operation} failed with")
            raise
        finally:
            caller.has_ended = True
        if operation == "alert.subscribe":
            caller.has_ended = False
            self._subscriptions[content["subscriptionId"]] = caller
        elif operation == "alert.unsubscribe" and content["subscriptionId"] in self._subscriptions:
            self._subscriptions.pop(content["subscriptionId"]).has_ended = True
        response = _read(contract["response"], json.loads(answer or b"{}"), f"The plugin's answer to {operation}")
        refuse_answer(operation, response)
        return response

    async def ask(self, caller: "_Caller", operation: str, request: Mapping[str, object] | None) -> Any:
        content = _copy(request or {})
        if caller.has_ended or self._has_ended:
            raise HostError("The reeve_host is no longer alive.", "INVALID_STATE")
        refuse_scope(operation, caller.scope)
        try:
            _read(OPERATIONS[operation]["request"], content, f"The request of {operation}")
        except HostError as mistake:
            self._mistakes.append(mistake)
            raise
        refuse_use(operation, caller.scope, caller.within, self._dispatcher.operations)
        self._asked.append((operation, content))
        await asyncio.sleep(0)
        try:
            answer = self._answer(operation, content)
            self._note(operation, content)
            return answer
        finally:
            self._asked_more.set()

    def set_answer(self, operation: str, answer: Answer) -> None:
        _check_known(operation)
        if not callable(answer):
            _check_answer(operation, answer)
        self._answers[operation] = answer

    def requests(self, operation: str) -> list[Any]:
        _check_known(operation)
        return [request for name, request in self._asked if name == operation]

    async def until(self, condition: Callable[[], object]) -> None:
        try:
            async with asyncio.timeout(self._patience):
                while not condition():
                    self._asked_more.clear()
                    await self._asked_more.wait()
        except TimeoutError:
            asked = ", ".join(dict.fromkeys(name for name, _ in self._asked)) or "nothing"
            message = f"The condition did not hold within {self._patience:g} s. The plugin asked for {asked}."
            raise AssertionError(message) from None

    async def advance(self, seconds: float) -> None:
        try:
            async with asyncio.timeout(self._patience):
                await self._clock.advance(seconds)
        except TimeoutError:
            raise AssertionError(f"The plugin did not finish a refresh within {self._patience:g} s.") from None

    def type_of(self, source_id: str) -> str:
        if source_id not in self.devices:
            raise ValueError(f"The plugin has reported no device '{source_id}'.")
        kind = self.devices[source_id]["deviceKind"]
        return kind[0].upper() + kind[1:]

    async def _run(self, name: str, work: Coroutine[Any, Any, object]) -> bytes | None:
        context = contextvars.copy_context()
        context.run(clock.set, self._clock)
        task = asyncio.create_task(work, name=name, context=context)
        try:
            async with asyncio.timeout(self._patience):
                await self._clock.finish(task)
            return answer_of(name, task)
        except TimeoutError:
            raise AssertionError(f"The plugin did not answer '{name}' within {self._patience:g} s.") from None
        finally:
            if not task.done():
                task.cancel()
                await asyncio.wait([task], timeout=self._patience)

    def _answer(self, operation: str, request: Any) -> Any:
        answer = self._answers.get(operation)
        try:
            if callable(answer):
                answer = _outcome(answer, request)
            _check_answer(operation, answer)
        except Exception as mistake:
            self._mistakes.append(mistake)
            raise
        if isinstance(answer, HostError):
            raise HostError(answer.message, answer.code, answer.details)
        return _copy(answer or {})

    def _note(self, operation: str, request: Any) -> None:
        match operation, request:
            case "device.discovered", {"device": device}:
                self.devices[device["sourceId"]] = device
                self.online[device["sourceId"]] = True
            case "device.removed", {"sourceId": source_id}:
                for reported in (self.devices, self.states, self.online):
                    reported.pop(source_id, None)
            case "device.state", {"sourceId": source_id} if source_id in self.devices:
                self.online[source_id] = True
                if state := request.get("state"):
                    self.states[source_id] = state
            case "device.availability", {"sourceId": source_id, "online": online} if source_id in self.devices:
                self.online[source_id] = online
            case _:
                pass


class _Caller:
    def __init__(self, reeve: _Reeve, scope: str, within: str | None = None) -> None:
        self.scope = scope
        self.within = within
        self.has_ended = False
        self._reeve = reeve

    async def ask(self, operation: str, request: Mapping[str, object] | None) -> Any:
        return await self._reeve.ask(self, operation, request)


def _copy(record: object) -> Any:
    return json.loads(json_of(record))


def _defaults(factory: Mapping[str, Any]) -> dict[str, str]:
    fields = factory.get("configurationSchema", [])
    return {field["name"]: field["defaultValue"] for field in fields if field["required"] and field.get("defaultValue")}


def _text(value: object) -> str:
    return str(value).lower() if isinstance(value, bool) else str(value)


def _sent(key: str, value: Value) -> Mapping[str, object]:
    match value:
        case bool():
            return {"key": key, "kind": "Toggle", "boolValue": value}
        case int() | float():
            return {"key": key, "kind": "Number", "numberValue": value}
        case str():
            raise ValueError(f"The text for '{key}' needs its kind, see the documentation of Instance.command.")
        case Mapping() if "kind" in value:
            return {"key": key, **value}
        case Mapping():
            return {"key": key, "kind": "Color", "colorValue": value}
        case _:
            return {"key": key, "kind": "TokenSet", "tokensValue": list(value)}


def _scope(operation: str, is_of_instance: bool) -> str:
    scopes = OPERATIONS[operation]["scopes"]
    if is_of_instance and "instance" not in scopes:
        raise ValueError(f"Reeve asks '{operation}' without an instance. Use the call of the Harness.")
    if not is_of_instance and scopes == ["instance"]:
        raise ValueError(f"Reeve asks '{operation}' of an instance. Use the call of the Instance.")
    return "instance" if is_of_instance else next(scope for scope in scopes if scope != "instance")


def _read(schema: Schema, record: Any, what: str) -> Any:
    try:
        check(schema, record)
    except Mismatch as mismatch:
        raise HostError(f"{what} cannot be read: {mismatch}", "INVALID_JSON") from None
    return record


def _check_known(operation: str) -> None:
    if OPERATIONS.get(operation, {}).get("direction") != "host":
        raise ValueError(f"'{operation}' is not an operation that a plugin asks of Reeve.")


def _outcome(answer: Callable[[Any], Mapping[str, object] | None], request: Any) -> Mapping[str, object] | HostError:
    try:
        return answer(request) or {}
    except HostError as refusal:
        return refusal


def _check_answer(operation: str, answer: Mapping[str, object] | HostError | None) -> None:
    try:
        if not isinstance(answer, HostError):
            check(OPERATIONS[operation]["response"], _copy(answer or {}))
        elif answer.details is not None:
            check(ERROR_DETAILS.get(answer.code, {}), _copy(answer.details))
    except Mismatch as mismatch:
        if answer is None:
            raise AssertionError(f"The plugin asked for '{operation}', and the test has no answer to it.") from None
        raise ValueError(f"The answer of the test to '{operation}' is wrong: {mismatch}") from None
