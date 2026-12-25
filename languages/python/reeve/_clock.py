import asyncio
import time
from contextvars import ContextVar
from typing import NamedTuple


class Clock:
    def now(self) -> float:
        return time.monotonic()

    async def sleep(self, seconds: float) -> None:
        await asyncio.sleep(seconds)


class _Sleep(NamedTuple):
    until: float
    end: asyncio.Future[None]


class ManualClock(Clock):
    def __init__(self) -> None:
        self._now = 0.0
        self._sleeping: dict[asyncio.Task[object], _Sleep] = {}
        self._changed = asyncio.Event()

    def now(self) -> float:
        return self._now

    async def sleep(self, seconds: float) -> None:
        task = asyncio.current_task()
        assert task is not None
        end = asyncio.get_running_loop().create_future()
        self._sleeping[task] = _Sleep(self._now + seconds, end)
        self._changed.set()
        try:
            await end
        finally:
            self._sleeping.pop(task, None)

    async def finish(self, task: asyncio.Task[object]) -> None:
        while not task.done():
            await self._rest(task)
            if task in self._sleeping:
                await self.advance(self._sleeping[task].until - self._now)

    async def advance(self, seconds: float) -> None:
        until = self._now + seconds
        while task := self._next(until):
            sleep = self._sleeping.pop(task)
            self._now = sleep.until
            sleep.end.set_result(None)
            await self._rest(task)
        self._now = max(self._now, until)

    def _next(self, until: float) -> asyncio.Task[object] | None:
        due = [task for task, sleep in self._sleeping.items() if sleep.until <= until]
        return min(due, key=lambda task: self._sleeping[task].until, default=None)

    async def _rest(self, task: asyncio.Task[object]) -> None:
        def ended(_: asyncio.Task[object]) -> None:
            self._changed.set()

        task.add_done_callback(ended)
        while not (task.done() or task in self._sleeping):
            self._changed.clear()
            await self._changed.wait()
        task.remove_done_callback(ended)


_REAL = Clock()
clock: ContextVar[Clock] = ContextVar("reeve_clock", default=_REAL)
