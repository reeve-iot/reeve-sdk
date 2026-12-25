import asyncio
import json
from collections.abc import Mapping
from functools import cached_property
from inspect import ismethod

from ._configuration import typed
from ._errors import FAILED, HostError, PluginError
from ._host import Host
from ._json import json_of
from ._logging import log
from ._plugin import Plugin, operations_of
from .operations import WITH_OR_WITHOUT_INSTANCE


class Instance:
    def __init__(self, host: Host, plugin: type[Plugin], configuration: bytes, fields: Mapping[str, str]) -> None:
        self._host = host
        self._type = plugin
        self._configuration = configuration
        self._fields = fields

    @cached_property
    def plugin(self) -> Plugin:
        return self._type(self._host, typed(json.loads(self._configuration), self._fields))

    async def start(self) -> None:
        await self.plugin.start()

    async def stop(self) -> None:
        await self.plugin.stop()


class Dispatcher:
    def __init__(self, plugin: type[Plugin], fields: Mapping[str, str]) -> None:
        self._plugin = plugin
        self._fields = fields
        self.operations = operations_of(plugin)

    def create(self, host: Host, configuration: bytes) -> Instance:
        return Instance(host, self._plugin, configuration, self._fields)

    async def answer(self, instance: Instance | None, host: Host, operation: str, request: bytes | None) -> object:
        plugin = None if instance is None else instance.plugin
        handler = getattr(self._plugin if plugin is None else plugin, self.operations[operation])
        if plugin is None and not ismethod(handler):
            raise PluginError(f"'{operation}' needs an instance.", "INVALID_STATE")
        try:
            content = json.loads(request or b"{}")
        except ValueError as error:
            raise PluginError(f"The request of '{operation}' is not JSON: {error}", "INVALID_JSON") from error
        if operation in WITH_OR_WITHOUT_INSTANCE:
            return await handler(plugin, host, content)
        return await handler(host, content)


def answer_of(name: str, work: asyncio.Task[object]) -> bytes | None:
    try:
        result = work.result()
        return None if result is None else json_of(result)
    except asyncio.CancelledError as error:
        raise PluginError("The call was given up.", "CANCELLED") from error
    except (PluginError, HostError) as error:
        log.debug("%s failed", name, exc_info=error)
        details = _details_of_block(error) if name == "block.execute" else error.details
        raise PluginError(error.message, error.code, details) from error
    except Exception as error:
        log.error("%s failed", name, exc_info=error)
        kind, text = type(error).__name__, str(error)
        raise PluginError(f"{kind}: {text}" if text else kind) from error


def _details_of_block(error: PluginError | HostError) -> Mapping[str, object] | None:
    if error.details is not None and (isinstance(error, PluginError) or "kind" in error.details):
        return error.details
    return None if error.code == FAILED else {"kind": "Coded", "workflowCode": error.code}
