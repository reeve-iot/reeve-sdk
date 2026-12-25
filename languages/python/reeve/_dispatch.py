import asyncio
import json
from collections.abc import Generator, Mapping
from contextlib import contextmanager
from functools import cached_property
from inspect import ismethod

from ._configuration import typed
from ._errors import FAILED, HostError, PluginError, reason_of
from ._host import Host
from ._json import json_of
from ._logging import log
from ._operations import WITH_OR_WITHOUT_INSTANCE
from ._plugin import Plugin, operations_of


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
        with _exit_as_failure():
            await self.plugin.start()

    async def stop(self) -> None:
        with _exit_as_failure():
            await self.plugin.stop()


class Dispatcher:
    def __init__(self, plugin: type[Plugin], fields: Mapping[str, str]) -> None:
        self._plugin = plugin
        self._fields = fields
        self.operations = operations_of(plugin)

    def create(self, host: Host, configuration: bytes) -> Instance:
        return Instance(host, self._plugin, configuration, self._fields)

    async def answer(self, instance: Instance | None, host: Host, operation: str, request: bytes | None) -> object:
        with _exit_as_failure():
            return await self._answer(instance, host, operation, request)

    async def _answer(self, instance: Instance | None, host: Host, operation: str, request: bytes | None) -> object:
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


@contextmanager
def _exit_as_failure() -> Generator[None]:
    try:
        yield
    except SystemExit as error:
        raise RuntimeError(f"The plugin called sys.exit({error.code!r}), which would end all its instances.") from error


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
        raise PluginError(reason_of(error)) from error


def _details_of_block(error: PluginError | HostError) -> Mapping[str, object] | None:
    if error.details is not None and (isinstance(error, PluginError) or "kind" in error.details):
        return error.details
    return None if error.code == FAILED else {"kind": "Coded", "workflowCode": error.code}
