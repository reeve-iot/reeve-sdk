"""Write a Reeve plugin in Python.

A plugin is a class with the coroutines of `Plugin`, handed to `run` at the end of the plugin's `main.py`:

    import reeve
    from reeve.records import Empty, HealthReport


    class Lamp(reeve.Plugin):
        async def start(self) -> None:
            await self.host.device_discovered({"device": {...}})

        async def health_get(self, host: reeve.Host, request: Empty) -> HealthReport:
            return {"status": "Healthy"}


    if __name__ == "__main__":
        reeve.run(Lamp)

All of it runs on one asyncio event loop. The operations and their JSON are the ones of `native/operations.json`:
`Plugin` has a method to override for each that Reeve asks, `Host` a method for each that the plugin asks, and
`reeve.records` the types of what they carry.
"""

from ._errors import HostError, PluginError
from ._host import Host
from ._operation import operation
from ._plugin import Plugin
from ._run import run

__all__ = ["Host", "HostError", "Plugin", "PluginError", "operation", "run"]
