import asyncio
import logging
import math
import sys
from collections.abc import Mapping
from typing import Any, ClassVar, Self

import reeve
from reeve.records import ConfigFlowStep, NativePluginFacts, RepairFlowStartRequest

type Request = Mapping[str, Any]

log = logging.getLogger("lamp")
background: set[asyncio.Task[None]] = set()
lights_out = asyncio.Event()


def begin(task: asyncio.Task[None]) -> None:
    background.add(task)
    task.add_done_callback(background.discard)


class Device(reeve.Plugin):
    @reeve.operation("health.get")
    async def health(self, host: reeve.Host, request: Request) -> object:
        raise NotImplementedError


class Lamp(Device):
    facts: ClassVar[NativePluginFacts] = {"discoveryProviderType": "lamp"}
    made = 0

    def __init__(self, host: reeve.Host, configuration: Mapping[str, Any]) -> None:
        super().__init__(host, configuration)
        if configuration["address"] == "nowhere":
            raise LookupError("no lamp lives there")
        Lamp.made += 1

    async def start(self) -> None:
        match self.configuration["address"]:
            case "locked":
                raise reeve.PluginError("The lamp refused the password.")
            case "quit":
                sys.exit("no lamp")
            case "slow":
                log.info("waiting for the lamp")
                await asyncio.Event().wait()
            case _:
                await self.host.call("device.discovered", {"device": {"friendlyName": "Lämpchen"}})

    async def stop(self) -> None:
        await self.host.call("device.removed")

    async def health(self, host: reeve.Host, request: Request) -> object:
        return {"configuration": dict(self.configuration), "made": Lamp.made}

    @reeve.operation("input.command")
    async def command(self, host: reeve.Host, request: Request) -> None:
        key = {"scene"} if request["key"] == "scene" else request["key"]
        raise reeve.PluginError(f"{request['key']} cannot be set", "NOT_SUPPORTED", {"key": key})

    @reeve.operation("input.command_raw")
    async def command_raw(self, host: reeve.Host, request: Request) -> None:
        raise ZeroDivisionError("the lamp has no brightness") if request else TimeoutError

    @reeve.operation("input.resync")
    async def resync(self, host: reeve.Host, request: Request) -> None:
        log.info("resync began")
        try:
            await asyncio.Event().wait()
        finally:
            log.info("resync ended")

    @reeve.operation("input.redescribe")
    async def redescribe(self, host: reeve.Host, request: Request) -> object:
        return await host.call("devices.get", request)

    @reeve.operation("menu.get")
    async def menu(self, host: reeve.Host, request: Request) -> object:
        return {"brightness": math.nan}

    @reeve.operation("view.build")
    async def view(self, host: reeve.Host, request: Request) -> None:
        log.log(5, "a trace")
        log.debug("a detail")
        log.info("a line for %s", "people")
        log.warning("a doubt")
        log.error("a fault")
        log.critical("the end")

    @reeve.operation("diagnostics.collect")
    async def diagnostics(self, host: reeve.Host, request: Request) -> None:
        async def fail() -> None:
            raise RuntimeError("the background gave in")

        begin(asyncio.create_task(fail()))

    @reeve.operation("connection.lost")
    async def quit(self, host: reeve.Host, request: Request) -> None:
        sys.exit(3)

    @classmethod
    async def repair_flow_start(
        cls, instance: Self | None, host: reeve.Host, request: RepairFlowStartRequest
    ) -> ConfigFlowStep:
        address = "nowhere" if instance is None else instance.configuration["address"]
        return {"id": request["repairFlowId"], "title": address, "mode": "Form"}

    @classmethod
    @reeve.operation("block.execute")
    async def execute(cls, host: reeve.Host, request: Request) -> object:
        log.info("the block ran")
        return {"outputs": {"sum": sum(request["inputs"])}, "clock": await host.call("script.clock")}

    @classmethod
    @reeve.operation("config_flow.start")
    async def begin_flow(cls, host: reeve.Host, request: Request) -> None:
        async def ask_when_dark() -> None:
            await lights_out.wait()
            log.debug("a detail after the answer")
            try:
                await host.call("host.info")
            except reeve.HostError as error:
                log.info("%s: %s", error.code, error)

        begin(asyncio.create_task(ask_when_dark()))

    @classmethod
    @reeve.operation("config_flow.ended")
    async def end_flow(cls, host: reeve.Host, request: Request) -> None:
        lights_out.set()
        await asyncio.gather(*background)

    @classmethod
    @reeve.operation("alert.subscribe")
    async def subscribe(cls, host: reeve.Host, request: Request) -> None:
        log.info("subscribed")


if __name__ == "__main__":
    reeve.run(Lamp)
