from collections.abc import Awaitable, Callable, Mapping
from typing import Any

type Ask = Callable[[str, Mapping[str, object] | None], Awaitable[Any]]


class Host:
    """Reeve, as an instance, the plugin type or one call sees it.

    The host of an instance is `Plugin.host`, for all that is not part of a call. Every call brings one of its own: what
    is asked through it belongs to that call, is given up with it, and fails after the answer was sent. Only the one of
    `alert.subscribe` can be kept: it stands for the subscription until that ends.
    """

    def __init__(self, ask: Ask) -> None:
        self._ask = ask

    async def call(self, operation: str, request: Mapping[str, object] | None = None) -> Any:
        """Asks Reeve for an operation by its name and returns the answer. A failure is a `HostError`."""
        return await self._ask(operation, request)
