from collections.abc import Awaitable, Callable, Mapping
from typing import Any

from ._operations import HostOperations

type Ask = Callable[[str, Mapping[str, object] | None], Awaitable[Any]]


class Host(HostOperations):
    """Reeve, as an instance, the plugin type or one call sees it.

    The host of an instance is `Plugin.host`, for all that is not part of a call. Every call brings one of its own: what
    is asked through it belongs to that call, is given up with it, and fails after the answer was sent. Only the one of
    `alert.subscribe` can be kept: it stands for the subscription until that ends.

    Every operation has a method, `device_state` for `device.state`, that takes and returns the records of
    `reeve.records`. A failure is a `HostError`.
    """

    def __init__(self, ask: Ask) -> None:
        self._ask = ask

    async def call(self, operation: str, request: Mapping[str, object] | None = None) -> Any:
        """Asks Reeve for an operation by its name, for one that is newer than this package, and returns the answer."""
        return await self._ask(operation, request)
