import asyncio
import ctypes
import itertools
import json
from collections.abc import Mapping
from ctypes import CFUNCTYPE, POINTER, byref, c_char_p, c_int, c_int32, c_uint32, c_void_p
from typing import Any

from ._errors import FAILED, HostError

OK = 0

Create = CFUNCTYPE(c_int32, c_void_p, c_void_p, c_char_p, POINTER(c_void_p))
StartOrStop = CFUNCTYPE(None, c_void_p, c_void_p)
Destroy = CFUNCTYPE(None, c_void_p)
Call = CFUNCTYPE(None, c_void_p, c_void_p, c_void_p, c_char_p, c_char_p, c_void_p)
Done = CFUNCTYPE(None, c_void_p, c_int32, c_char_p, c_char_p)


class Table(ctypes.Structure):
    _fields_ = (
        ("struct_size", c_uint32),
        ("plugin_type_id", c_char_p),
        ("operations", POINTER(c_char_p)),
        ("facts_json", c_char_p),
        ("user", c_void_p),
        ("create", Create),
        ("start", StartOrStop),
        ("stop", StartOrStop),
        ("destroy", Destroy),
        ("call", Call),
    )


class Library:
    def __init__(self) -> None:
        library = ctypes.CDLL("libreeve.so.1")
        self._run = library.reeve_run
        self._run.argtypes = [POINTER(Table), c_int, POINTER(c_char_p)]
        self._run.restype = c_int32
        self._call_async = library.reeve_call_async
        self._call_async.argtypes = [c_void_p, c_char_p, c_char_p, Done, c_void_p]
        self._call_async.restype = c_int32
        self._reply_ok = library.reeve_reply_ok
        self._reply_ok.argtypes = [c_void_p, c_char_p]
        self._reply_ok.restype = None
        self._reply_fail = library.reeve_reply_fail
        self._reply_fail.argtypes = [c_void_p, c_char_p, c_char_p, c_char_p]
        self._reply_fail.restype = None
        self._cancelled = library.reeve_cancelled
        self._cancelled.argtypes = [c_void_p, c_int32]
        self._cancelled.restype = c_int32
        self._log = library.reeve_log
        self._log.argtypes = [c_void_p, c_int32, c_char_p]
        self._log.restype = None
        self._last_error = library.reeve_last_error
        self._last_error.argtypes = [POINTER(c_void_p)]
        self._last_error.restype = c_int32
        self._free = library.reeve_free
        self._free.argtypes = [c_void_p]
        self._free.restype = None
        self._done = Done(self._answered)
        self._keys = itertools.count(1)
        self._asked: dict[int, asyncio.Future[Any]] = {}

    def run(self, table: Table, arguments: list[bytes]) -> HostError | None:
        values = (c_char_p * (len(arguments) + 1))(*arguments, None)
        return None if self._run(byref(table), len(arguments), values) == OK else self._failure()

    async def ask(self, host: int, operation: str, request: Mapping[str, object] | None) -> Any:
        content = None if request is None else json_of(request)
        key = next(self._keys)
        answer = self._asked[key] = asyncio.get_running_loop().create_future()
        if self._call_async(host, text_of(operation), content, self._done, key) != OK:
            del self._asked[key]
            raise self._failure()
        return await answer

    def reply_ok(self, reply: int, answer: bytes | None) -> None:
        self._reply_ok(reply, answer)

    def reply_fail(self, reply: int, code: str, message: str, details: Mapping[str, object] | None) -> None:
        self._reply_fail(reply, text_of(code), text_of(message), None if details is None else json_of(details))

    def cancelled(self, host: int, wait_ms: int) -> int:
        return self._cancelled(host, wait_ms)

    def log(self, host: int, level: int, message: str) -> None:
        self._log(host, level, text_of(message))

    def _answered(self, key: int, status: int, response: bytes | None, error: bytes | None) -> None:
        answer = self._asked.pop(key)
        answer.get_loop().call_soon_threadsafe(_settle, answer, status, response, error)

    def _failure(self) -> HostError:
        text = c_void_p()
        self._last_error(byref(text))
        if text.value is None:
            return _host_error(None)
        try:
            return _host_error(ctypes.string_at(text.value))
        finally:
            self._free(text)


def text_of(text: str) -> bytes:
    return text.replace("\0", "").encode(errors="replace")


def json_of(value: object) -> bytes:
    return json.dumps(value, ensure_ascii=False, allow_nan=False).encode()


def _settle(answer: asyncio.Future[Any], status: int, response: bytes | None, error: bytes | None) -> None:
    if answer.done():
        return
    if status == OK:
        answer.set_result(json.loads(response or b"{}"))
    else:
        answer.set_exception(_host_error(error))


def _host_error(error: bytes | None) -> HostError:
    content = json.loads(error or b"{}")
    return HostError(
        content.get("message") or "Reeve gave no reason.", content.get("code") or FAILED, content.get("details")
    )
