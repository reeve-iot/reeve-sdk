from collections.abc import Mapping
from typing import Any

import reeve
from reeve.devices import Device, toggle
from reeve.polling import PollingPlugin
from reeve.records import DiscoveredSensorDevice, SensorDevice


class Door(Device):
    is_open = False

    def description(self) -> DiscoveredSensorDevice:
        return {"deviceKind": "sensor", **self.identity, "contactOpen": toggle("open", "Open")}

    def state(self) -> SensorDevice:
        return {"type": "Sensor", **self.identity, "online": True, "contactOpen": self.is_open}


class Doors(PollingPlugin):
    interval = 0

    def __init__(self, host: reeve.Host, configuration: Mapping[str, Any]) -> None:
        super().__init__(host, configuration)
        self.door = Door("door", "Door")
        self.devices = [self.door]

    async def refresh(self) -> None:
        self.door.is_open = not self.door.is_open


if __name__ == "__main__":
    reeve.run(Doors)
