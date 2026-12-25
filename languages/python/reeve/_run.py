import asyncio
import contextvars
import ctypes
import itertools
import json
import os
import sys
import threading
from collections.abc import Coroutine, Mapping
from ctypes import c_char_p
from functools import partial
from pathlib import Path
from typing import Any, NamedTuple, NoReturn

from ._configuration import declared_fields
from ._dispatch import Dispatcher, Instance, answer_of
from ._errors import HostError, PluginError
from ._host import Host
from ._json import json_of
from ._library import OK, Call, Create, Destroy, Library, StartOrStop, Table, text_of
from ._logging import current_host, log_to_host
from ._plugin import Plugin

_BUILD_FILE = "reeve-native.json"
_WAIT_MS = 200


def run(plugin: type[Plugin]) -> NoReturn:
    """Runs the plugin until Reeve stops it, then ends the process. This is the last line of `main.py`.

    `plugin` is the class whose instances are the configured instances. What the plugin is called and which fields its
    configuration has is read from the `reeve-native.json` beside `main.py`.
    """
    build = json.loads((Path(sys.argv[0]).resolve().parent / _BUILD_FILE).read_bytes())
    with asyncio.Runner() as runner:
        failure = runner.run(_serve(plugin, build))
        if failure is not None:
            print(failure, file=sys.stderr)
        sys.stdout.flush()
        sys.stderr.flush()
        os._exit(0 if failure is None else 1)


async def _serve(plugin: type[Plugin], build: Mapping[str, Any]) -> HostError | None:
    library = Library()
    log_to_host(library)
    loop = asyncio.get_running_loop()
    loop.set_exception_handler(lambda loop, context: loop.default_exception_handler(context))
    table = _Callbacks(library, loop, plugin, declared_fields(build)).table(build["pluginTypeId"])
    ended: asyncio.Future[HostError | None] = loop.create_future()

    def run_library() -> None:
        failure = library.run(table, [os.fsencode(argument) for argument in sys.argv])
        loop.call_soon_threadsafe(ended.set_result, failure)

    threading.Thread(target=run_library, name="libreeve", daemon=True).start()
    return await ended


class _Created(NamedTuple):
    handle: int
    instance: Instance


class _Work:
    def __init__(
        self, library: Library, name: str, log_host: int, reply: int, work: Coroutine[Any, Any, object]
    ) -> None:
        self.finished = False
        self._library = library
        self._name = name
        self._log_host = log_host
        self._reply = reply
        self._work = work
        self._task: asyncio.Task[object] | None = None

    def begin(self) -> None:
        context = contextvars.copy_context()
        context.run(current_host.set, self._log_host)
        self._task = asyncio.get_running_loop().create_task(self._work, name=self._name, context=context)
        self._task.add_done_callback(self._finish, context=context)

    def give_up(self) -> None:
        if self._task is not None:
            self._task.cancel()

    def _finish(self, task: asyncio.Task[object]) -> None:
        try:
            answer = answer_of(self._name, task)
        except PluginError as error:
            self._library.reply_fail(self._reply, error.code, error.message, error.details)
        else:
            self._library.reply_ok(self._reply, answer)
        self.finished = True


class _Callbacks:
    def __init__(
        self, library: Library, loop: asyncio.AbstractEventLoop, plugin: type[Plugin], fields: Mapping[str, str]
    ) -> None:
        self._library = library
        self._loop = loop
        self._facts = plugin.facts
        self._dispatcher = Dispatcher(plugin, fields)
        self._created: dict[int, _Created] = {}
        self._keys = itertools.count(1)

    def table(self, plugin_type_id: str) -> Table:
        names = [text_of(name) for name in self._dispatcher.operations]
        return Table(
            struct_size=ctypes.sizeof(Table),
            plugin_type_id=text_of(plugin_type_id),
            operations=(c_char_p * (len(names) + 1))(*names, None),
            facts_json=json_of(self._facts) if self._facts else None,
            create=Create(self._create),
            start=StartOrStop(self._start),
            stop=StartOrStop(self._stop),
            destroy=Destroy(self._destroy),
            call=Call(self._call),
        )

    def _create(self, _user: int | None, host: int, configuration: bytes, instance: Any) -> int:
        key = next(self._keys)
        self._created[key] = _Created(host, self._dispatcher.create(self._host(host), configuration))
        instance[0] = key
        return OK

    def _start(self, key: int, reply: int) -> None:
        host, instance = self._created[key]
        self._watch(self._begin("start", host, reply, instance.start()), host)

    def _stop(self, key: int, reply: int) -> None:
        host, instance = self._created[key]
        self._begin("stop", host, reply, instance.stop())

    def _destroy(self, key: int) -> None:
        self._loop.call_soon_threadsafe(self._created.pop, key)

    def _call(
        self, _user: int | None, key: int | None, host: int, operation: bytes, request: bytes | None, reply: int
    ) -> None:
        name = operation.decode()
        log_host, instance = (host, None) if key is None else self._created[key]
        answer = self._dispatcher.answer(instance, self._host(host), name, request)
        self._watch(self._begin(name, log_host, reply, answer), host)

    def _host(self, handle: int) -> Host:
        return Host(partial(self._library.ask, handle))

    def _begin(self, name: str, log_host: int, reply: int, answer: Coroutine[Any, Any, object]) -> _Work:
        work = _Work(self._library, name, log_host, reply, answer)
        self._loop.call_soon_threadsafe(work.begin)
        return work

    def _watch(self, work: _Work, host: int) -> None:
        while not work.finished:
            if self._library.cancelled(host, _WAIT_MS) != 0:
                self._loop.call_soon_threadsafe(work.give_up)
                return
