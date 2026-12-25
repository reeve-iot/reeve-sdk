"""Write a Reeve plugin in Python.

A plugin is a class with the coroutines of `Plugin`, handed to `run` in the plugin's `main.py`. All of them run on one
asyncio event loop. The operations and their JSON are the ones of `native/operations.json`.
"""

import asyncio
import ctypes
import itertools
import json
import logging
import os
import sys
import threading
import traceback
from ctypes import CFUNCTYPE, POINTER, byref, c_char_p, c_int32, c_uint32, c_void_p

__all__ = ["Host", "HostError", "Plugin", "PluginError", "run"]

_FAILED = -4
_FAILED_CODE = "FAILED"

_Create = CFUNCTYPE(c_int32, c_void_p, c_void_p, c_char_p, POINTER(c_void_p))
_Reply = CFUNCTYPE(None, c_void_p, c_void_p)
_Destroy = CFUNCTYPE(None, c_void_p)
_Call = CFUNCTYPE(None, c_void_p, c_void_p, c_void_p, c_char_p, c_char_p, c_void_p)
_Done = CFUNCTYPE(None, c_void_p, c_int32, c_char_p, c_char_p)


class _Table(ctypes.Structure):
    _fields_ = [
        ("size", c_uint32),
        ("plugin_type_id", c_char_p),
        ("operations", POINTER(c_char_p)),
        ("facts", c_char_p),
        ("user", c_void_p),
        ("create", _Create),
        ("start", _Reply),
        ("stop", _Reply),
        ("destroy", _Destroy),
        ("call", _Call),
    ]


def _library():
    library = ctypes.CDLL("libreeve.so.1")
    library.reeve_run.argtypes = [POINTER(_Table), ctypes.c_int, c_void_p]
    library.reeve_call_async.argtypes = [c_void_p, c_char_p, c_char_p, _Done, c_void_p]
    library.reeve_reply_ok.argtypes = [c_void_p, c_char_p]
    library.reeve_reply_ok.restype = None
    library.reeve_reply_fail.argtypes = [c_void_p, c_char_p, c_char_p, c_char_p]
    library.reeve_reply_fail.restype = None
    library.reeve_last_error.argtypes = [POINTER(c_void_p)]
    library.reeve_free.argtypes = [c_void_p]
    library.reeve_free.restype = None
    return library


_reeve = _library()
_loop = asyncio.new_event_loop()
_pending = {}
_keys = itertools.count(1)


class HostError(Exception):
    """Reeve refused or failed a call. `error` is the JSON object it answered with."""

    def __init__(self, error):
        super().__init__(error.get("message") or error.get("code") or "the call failed")
        self.error = error


class PluginError(Exception):
    """An answer that fails with a code of `errorCodes` and a message for the user."""

    def __init__(self, message, code=_FAILED_CODE):
        super().__init__(message)
        self.code = code


class Host:
    """Reeve, as an instance or one call sees it."""

    def __init__(self, handle):
        self._handle = handle

    async def call(self, operation, request=None):
        """Calls an operation of Reeve and returns its answer."""
        key, answer = next(_keys), _loop.create_future()
        _pending[key] = answer
        if _reeve.reeve_call_async(self._handle, operation.encode(), _json(request or {}), _done, key) != 0:
            del _pending[key]
            raise HostError(_last_error())
        return await answer


class Plugin:
    """One configured instance of the plugin."""

    def __init__(self, host, configuration):
        self.host = host
        self.configuration = configuration

    async def start(self):
        """Starts the instance. An exception is the reason the start failed."""

    async def stop(self):
        """Stops the instance."""

    async def call(self, host, operation, request):
        """Answers one of the operations given to `run`."""
        raise PluginError(f"{operation} is not supported")


def run(plugin_type_id, plugin, operations):
    """Runs the plugin until Reeve stops it. `plugin` is called with a `Host` and the configuration of an instance."""
    instances = {}
    logging.basicConfig(level=logging.INFO, format="%(name)s: %(message)s")

    @_Create
    def create(_, host, configuration, instance):
        try:
            key = next(_keys)
            instances[key] = plugin(Host(host), json.loads(configuration))
            instance[0] = key
            return 0
        except Exception:
            traceback.print_exc()
            return _FAILED

    @_Reply
    def start(instance, reply):
        _answer(reply, lambda: instances[instance].start())

    @_Reply
    def stop(instance, reply):
        _answer(reply, lambda: instances[instance].stop())

    @_Destroy
    def destroy(instance):
        instances.pop(instance, None)

    @_Call
    def call(_, instance, host, operation, request, reply):
        name, content = operation.decode(), json.loads(request)
        _answer(reply, lambda: instances[instance].call(Host(host), name, content))

    names = (c_char_p * (len(operations) + 1))(*[name.encode() for name in operations], None)
    table = _Table(ctypes.sizeof(_Table), plugin_type_id.encode(), names, None, None, create, start, stop, destroy, call)
    threading.Thread(target=_loop.run_forever, name="reeve", daemon=True).start()
    status = _reeve.reeve_run(byref(table), 0, None)
    if status != 0:
        print(_last_error().get("message"), file=sys.stderr)
    sys.stdout.flush()
    os._exit(0 if status == 0 else 1)


@_Done
def _done(key, status, response, error):
    answer = _pending.pop(key)
    content = json.loads(response if status == 0 else error or b"{}") if response or status != 0 else None
    _loop.call_soon_threadsafe(_settle, answer, status, content)


def _settle(answer, status, content):
    if answer.cancelled():
        return
    if status == 0:
        answer.set_result(content)
    else:
        answer.set_exception(HostError(content))


def _answer(reply, work):
    async def run_and_reply():
        try:
            result = await work()
            _reeve.reeve_reply_ok(reply, None if result is None else _json(result))
        except PluginError as error:
            _reeve.reeve_reply_fail(reply, error.code.encode(), str(error).encode(), None)
        except Exception as error:
            traceback.print_exc()
            _reeve.reeve_reply_fail(reply, _FAILED_CODE.encode(), (str(error) or type(error).__name__).encode(), None)

    asyncio.run_coroutine_threadsafe(run_and_reply(), _loop)


def _json(value):
    return json.dumps(value, ensure_ascii=False).encode()


def _last_error():
    text = c_void_p()
    if _reeve.reeve_last_error(byref(text)) != 0 or not text.value:
        return {}
    try:
        return json.loads(ctypes.string_at(text))
    finally:
        _reeve.reeve_free(text)
