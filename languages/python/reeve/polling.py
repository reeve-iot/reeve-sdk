"""A plugin that asks its devices for their state again and again.

`PollingPlugin` reports the devices of the plugin and brings them their commands. The plugin says how to connect, how to
refresh, and what its devices are:

    class Lamps(PollingPlugin):
        interval = 10

        async def connect(self) -> None:
            session = await self.resources.enter_async_context(ClientSession())
            self.bridge = Bridge(session, self.configuration["address"])
            self.devices = [Lamp(self.bridge, name) for name in await self.bridge.lamps()]

        async def refresh(self) -> None:
            await self.bridge.update()

- The first refresh is part of `start`. If it fails, the start fails with its text.
- When a later one fails, all devices go offline and the health is `Degraded` with the reason, until one succeeds.
- A state is reported when it changed, and otherwise every five minutes, which shows Reeve that it is still true.
"""

from __future__ import annotations

import asyncio
import contextvars
import logging
from abc import abstractmethod
from collections.abc import Coroutine, Mapping, Sequence
from contextlib import AsyncExitStack
from dataclasses import dataclass
from typing import TYPE_CHECKING, Any

from ._clock import clock
from ._errors import PluginError, reason_of
from ._plugin import Plugin
from .devices import Device, values_of

if TYPE_CHECKING:
    from ._host import Host
    from .records import CanonicalDevice, Empty, HealthReport, InputCommandRequest, TypedDiscoveredDevice

__all__ = ["PollingPlugin"]

_REPEAT_SECONDS = 300

_log = logging.getLogger(__name__)


@dataclass
class _Known:
    description: TypedDiscoveredDevice
    state: CanonicalDevice | None = None
    at: float | None = None


class PollingPlugin(Plugin):
    """An instance that keeps its devices up to date. It answers `health.get`, `input.command` and `input.resync`.

    A subclass that overrides `start` or `stop` calls the one of this class too.
    """

    interval: float = 30
    """The seconds between the end of a refresh and the next one."""

    devices: Sequence[Device] = ()
    """The devices there are now. `connect` sets them, or `refresh` when they come and go.

    A device that is new, or has another description than before, is described to Reeve. One that is not among them any
    more goes offline; if it is gone for good, ask for `self.host.device_removed` as well.
    """

    settle_time: float = 0
    """The seconds between a command and the refresh that follows it, for devices that go on answering with their old
    state for a moment.
    """

    command_errors: type[Exception] | tuple[type[Exception], ...] = ()
    """The exceptions of the library that a command fails with when the device does not take it.

    People read their text after the name of the device. Any other exception, except a `PluginError`, is logged as a
    mistake of the plugin.
    """

    trouble: str | None = None
    """Why the last refresh failed, or `None`."""

    def __init__(self, host: Host, configuration: Mapping[str, Any]) -> None:
        super().__init__(host, configuration)
        self.resources = AsyncExitStack[bool | None]()
        """What to close when the instance stops or its start fails. `connect` puts sessions and connections here, with
        `await self.resources.enter_async_context(...)` or `self.resources.push_async_callback(...)`.
        """
        self.__polling: asyncio.Task[None] | None = None
        self.__known: dict[str, _Known] = {}
        self.__clock = clock.get()
        self.__context = contextvars.copy_context()
        self.__background: set[asyncio.Task[Any]] = set()
        self.__is_closing = False
        self.__updating = asyncio.Lock()
        self.__reporting = asyncio.Lock()

    async def connect(self) -> None:
        """Connects to the device or the service, as the first part of `start`."""

    @abstractmethod
    async def refresh(self) -> None:
        """Gets the newest values, from which `Device.state` is made then.

        Any exception means that the devices cannot be reached. The text of a `PluginError` is shown as it is. It has to
        come to an end by itself, so give a library that has no time limit one with `asyncio.timeout`.
        """

    async def start(self) -> None:
        try:
            await self.connect()
            await self.refresh()
            await self.report()
        except BaseException:
            await self.__close()
            raise
        self.__polling = self.run_in_background(self.__poll())

    async def stop(self) -> None:
        self.__polling = None
        await self.__close()

    def run_in_background[T](self, work: Coroutine[Any, Any, T]) -> asyncio.Task[T]:
        """Starts work of the instance and returns at once, so a plain function that a library calls back can use it:

            def pushed(self, state: State) -> None:
                self.run_in_background(self.report())

        A failure is logged. The stop, or a start that fails, cancels the work and waits for its end before it closes
        `resources`; from then on nothing is started any more. The work belongs to this instance, and so do its log
        lines, also when the callback comes from a socket that several instances share.
        """
        task = asyncio.create_task(work, context=self.__context.copy())
        self.__background.add(task)
        task.add_done_callback(self.__ended, context=self.__context)
        if self.__is_closing:
            task.cancel()
        return task

    async def update(self) -> None:
        """Refreshes and reports now, not after the interval. The failure of a refresh is `trouble` and not raised.

        Once the instance closes it does nothing.
        """
        async with self.__updating:
            if self.__is_closing:
                return
            try:
                await self.refresh()
                records = self.__records()
            except Exception as error:
                if not self.__is_closing:
                    await self.__fail(error)
                return
            if self.__is_closing:
                return
            if self.trouble is not None:
                self.trouble = None
                _log.info("The devices can be reached again")
            await self.__report(records)

    async def report(self) -> None:
        """Reports what changed, without a refresh. Call it when a library says that it has new values.

        While there is `trouble` it does nothing: only a refresh that succeeds brings the devices back. Nor does it do
        anything once the instance closes.
        """
        if self.trouble is None and not self.__is_closing:
            await self.__report(self.__records())

    async def health_get(self, host: Host, request: Empty, /) -> HealthReport:
        if self.trouble is not None:
            return {"status": "Degraded", "message": self.trouble}
        return {"status": "Unknown" if self.__polling is None else "Healthy"}

    async def input_command(self, host: Host, request: InputCommandRequest, /) -> None:
        source_id = request["sourceId"]
        device = next((device for device in self.devices if device.source_id == source_id), None)
        if device is None:
            raise PluginError(f"There is no device '{source_id}'.", "INVALID_OPERATION")
        try:
            await device.command(values_of(request["command"]))
        except Exception as error:
            if not isinstance(error, self.command_errors):
                raise
            reason = f": {error}" if str(error) else "."
            raise PluginError(f"{device.name} did not take the command{reason}") from error
        await self.__clock.sleep(self.settle_time)
        await self.update()

    async def input_resync(self, host: Host, request: Empty, /) -> None:
        async with self.__reporting:
            for known in self.__known.values():
                await self.__tell(await self.__describe(known.description), known.state)

    async def __close(self) -> None:
        self.__is_closing = True
        for task in self.__background:
            task.cancel()
        await asyncio.gather(*self.__background, return_exceptions=True)
        await self.resources.aclose()

    def __ended(self, task: asyncio.Task[Any]) -> None:
        self.__background.discard(task)
        if not task.cancelled() and (error := task.exception()) is not None:
            _log.error("Work in the background failed", exc_info=error)

    async def __poll(self) -> None:
        while True:
            await self.__clock.sleep(self.interval)
            try:
                await self.update()
            except Exception:
                _log.exception("The devices could not be reported")

    async def __fail(self, error: Exception) -> None:
        is_new = self.trouble is None
        self.trouble = reason_of(error)
        if is_new:
            trace = None if isinstance(error, PluginError) else error
            _log.warning("The devices cannot be reached: %s", self.trouble, exc_info=trace)
        async with self.__reporting:
            for known in self.__known.values():
                await self.__tell(known, None)

    def __records(self) -> list[tuple[TypedDiscoveredDevice, CanonicalDevice]]:
        return [(device.description(), device.state()) for device in self.devices]

    async def __report(self, records: list[tuple[TypedDiscoveredDevice, CanonicalDevice]]) -> None:
        async with self.__reporting:
            for description, state in records:
                known = self.__known.get(description["sourceId"])
                if known is None or known.description != description:
                    known = await self.__describe(description)
                await self.__tell(known, state if state["online"] else None)
            for source_id in self.__known.keys() - {description["sourceId"] for description, _ in records}:
                await self.__tell(self.__known[source_id], None)
                del self.__known[source_id]

    async def __describe(self, description: TypedDiscoveredDevice) -> _Known:
        await self.host.device_discovered({"device": description})
        self.__known[description["sourceId"]] = known = _Known(description)
        return known

    async def __tell(self, known: _Known, state: CanonicalDevice | None) -> None:
        now, source_id = self.__clock.now(), known.description["sourceId"]
        is_due = known.at is None or (state is not None and now - known.at >= _REPEAT_SECONDS)
        if known.state == state and not is_due:
            return
        if state is None:
            await self.host.device_availability({"sourceId": source_id, "online": False})
        else:
            await self.host.device_state({"sourceId": source_id, "state": state})
        known.state, known.at = state, now
