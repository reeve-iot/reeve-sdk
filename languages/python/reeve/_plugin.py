from __future__ import annotations

from collections.abc import Mapping
from inspect import getattr_static
from typing import TYPE_CHECKING, Any, ClassVar

from ._host import Host
from ._operation import name_of
from ._operations import PluginOperations

if TYPE_CHECKING:
    from .records import NativePluginFacts


class Plugin(PluginOperations):
    """One configured instance of the plugin.

    `host` is Reeve as this instance sees it. `configuration` has every field the manifest declares: an `int` for an
    `Integer`, a `bool` for a `Boolean` and text for the others, or `None` for a field that was left empty.

    The operations the plugin answers are the methods it overrides, `health_get` for `health.get`, and those it marks
    with `operation`. Reeve can ask them as soon as the instance is made, also before `start` is done and after `stop`.
    """

    facts: ClassVar[NativePluginFacts] = {}
    """What the plugin says about itself besides its operations."""

    def __init__(self, host: Host, configuration: Mapping[str, Any]) -> None:
        self.host = host
        self.configuration = configuration

    async def start(self) -> None:
        """Starts the instance. An exception fails the start, and its text is the reason people read."""

    async def stop(self) -> None:
        """Stops the instance."""


def operations_of(plugin: type[Plugin]) -> dict[str, str]:
    methods = {
        name: attribute
        for owner in reversed(plugin.__mro__)
        for attribute, member in vars(owner).items()
        if (name := name_of(member)) is not None
    }
    return {
        name: attribute
        for name, attribute in methods.items()
        if getattr_static(plugin, attribute) is not getattr_static(Plugin, attribute, None)
    }
