import reeve

SOURCE = "example-lamp"


class Lamp(reeve.Plugin):
    is_on = False

    async def start(self):
        await self.host.call("device.discovered", {"device": {
            "deviceKind": "light",
            "sourceId": SOURCE,
            "friendlyName": self.configuration["name"],
            "state": {"stateKey": "on", "displayName": "Power", "isControllable": True},
        }})
        await self.report()

    async def call(self, host, operation, request):
        match operation:
            case "health.get":
                return {"status": "Healthy", "message": "The lamp is ready."}
            case "input.command":
                for value in request["command"]["values"]:
                    if value["key"] != "light.isOn":
                        raise reeve.PluginError(f"{value['key']} cannot be set", "NOT_SUPPORTED")
                    self.is_on = value["boolValue"]
                await self.report()
            case _:
                return await super().call(host, operation, request)

    async def report(self):
        await self.host.call("device.state", {"sourceId": SOURCE, "state": {
            "type": "Light",
            "sourceId": SOURCE,
            "friendlyName": self.configuration["name"],
            "online": True,
            "isOn": self.is_on,
        }})


if __name__ == "__main__":
    reeve.run("example-python", Lamp, ["health.get", "input.command"])
