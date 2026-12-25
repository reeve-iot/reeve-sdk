import logging
from collections.abc import Callable
from typing import ClassVar

import reeve
from reeve.polling import PollingPlugin
from reeve.records import Empty

_log = logging.getLogger("radio")


class Radio(PollingPlugin):
    listeners: ClassVar[list[Callable[[], None]]] = []

    async def connect(self) -> None:
        self.listeners.append(self._heard)

    async def refresh(self) -> None:
        pass

    async def input_resync(self, host: reeve.Host, request: Empty, /) -> None:
        for listener in self.listeners:
            listener()

    def _heard(self) -> None:
        self.run_in_background(self._decode())

    async def _decode(self) -> None:
        _log.info("heard a frame")
        raise ValueError("the frame is cut off")


if __name__ == "__main__":
    reeve.run(Radio)
