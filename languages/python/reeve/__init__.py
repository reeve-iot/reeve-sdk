"""Write a Reeve plugin in Python.

A plugin is a class with the coroutines of `Plugin`, handed to `run` at the end of the plugin's `main.py`:

    import reeve


    class Lamp(reeve.Plugin):
        async def start(self) -> None:
            await self.host.call("device.discovered", {"device": {...}})

        @reeve.operation("health.get")
        async def health(self, host: reeve.Host, request: object) -> object:
            return {"status": "Healthy"}


    if __name__ == "__main__":
        reeve.run(Lamp)

All of it runs on one asyncio event loop. The operations and their JSON are the ones of `native/operations.json`.
"""

from ._errors import HostError, PluginError
from ._host import Host
from ._operation import operation
from ._plugin import Plugin
from ._run import run

__all__ = ["Host", "HostError", "Plugin", "PluginError", "operation", "run"]
