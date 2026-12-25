"""A lamp on the local network, a config flow that finds out whether it answers, and a workflow block."""

from collections.abc import Mapping

import reeve
from reeve import flows
from reeve.devices import Device, Value, number, toggle
from reeve.polling import PollingPlugin
from reeve.records import (
    BlockExecuteRequest,
    BlockExecuteResponse,
    ConfigFlowStep,
    ConfigFlowSubmitRequest,
    DiscoveredLightDevice,
    Empty,
    FlowSubmitResponse,
    LightDevice,
)

from lamp import Connection


class Lamp(Device):
    def __init__(self, connection: Connection) -> None:
        super().__init__(connection.state["id"], connection.state["name"])
        self.connection = connection

    def description(self) -> DiscoveredLightDevice:
        power = toggle("on", "Power", controllable=True)
        level = number("brightness", "Brightness", controllable=True, minimum=1, maximum=100, unit="percent")
        return {"deviceKind": "light", **self.identity, "state": power, "brightness": level}

    def state(self) -> LightDevice:
        state = self.connection.state
        return {
            "type": "Light",
            **self.identity,
            "online": True,
            "isOn": state["on"],
            "brightness": state["brightness"],
        }

    async def command(self, values: Mapping[str, Value]) -> None:
        for key, value in values.items():
            match key, value:
                case "light.isOn", bool(is_on):
                    await self.connection.send(on=is_on)
                case "light.brightness", int(level) | float(level):
                    await self.connection.send(brightness=round(level))
                case _:
                    raise self.cannot_set(key)


class LampPlugin(PollingPlugin):
    interval = 10

    async def connect(self) -> None:
        self.connection = Connection(self.configuration["address"], self.configuration["port"])
        await self.connection.send()
        self.devices = [Lamp(self.connection)]

    async def refresh(self) -> None:
        await self.connection.send()

    @classmethod
    async def config_flow_start(cls, host: reeve.Host, request: Empty) -> ConfigFlowStep:
        address = flows.field("address", "Address", description="The address of the lamp, such as 192.0.2.10.")
        port = flows.field("port", "Port", "Integer", default="4196")
        return flows.form("lamp", "Lamp", [address, port])

    @classmethod
    async def config_flow_submit(cls, host: reeve.Host, request: ConfigFlowSubmitRequest) -> FlowSubmitResponse:
        answers = request["answers"]
        try:
            await Connection(answers["address"], answers["port"]).send()
        except reeve.PluginError as error:
            return flows.retry(error.message)
        return flows.finish({"address": answers["address"], "port": answers["port"]})

    @classmethod
    async def block_execute(cls, host: reeve.Host, request: BlockExecuteRequest) -> BlockExecuteResponse:
        mired: float = request["inputs"]["Mired"]
        if mired <= 0:
            raise reeve.PluginError("Mired must be more than 0.", "NO_COLOR_TEMPERATURE")
        return {"outputs": {"Kelvin": 1_000_000 / mired}}


if __name__ == "__main__":
    reeve.run(LampPlugin)
