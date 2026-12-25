from collections.abc import Mapping
from typing import Any

import reeve

SOURCE = "example-lamp"


class Lamp(reeve.Plugin):
    is_on = False

    async def start(self) -> None:
        device = {
            "deviceKind": "light",
            "sourceId": SOURCE,
            "friendlyName": self.configuration["name"],
            "state": {"stateKey": "on", "displayName": "Power", "isControllable": True},
        }
        await self.host.call("device.discovered", {"device": device})
        await self.report()

    @reeve.operation("health.get")
    async def health(self, host: reeve.Host, request: Mapping[str, Any]) -> Mapping[str, Any]:
        return {"status": "Healthy", "message": "The lamp is ready."}

    @reeve.operation("input.command")
    async def command(self, host: reeve.Host, request: Mapping[str, Any]) -> None:
        for value in request["command"]["values"]:
            if value["key"] != "light.isOn":
                raise reeve.PluginError(f"{value['key']} cannot be set", "NOT_SUPPORTED")
            self.is_on = value["boolValue"]
        await self.report()

    async def report(self) -> None:
        state = {
            "type": "Light",
            "sourceId": SOURCE,
            "friendlyName": self.configuration["name"],
            "online": True,
            "isOn": self.is_on,
        }
        await self.host.call("device.state", {"sourceId": SOURCE, "state": state})


if __name__ == "__main__":
    reeve.run(Lamp)
