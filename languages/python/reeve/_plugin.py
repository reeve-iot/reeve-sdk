from __future__ import annotations

from collections.abc import Mapping
from inspect import getattr_static, iscoroutinefunction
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


_OF_THE_TYPE = {
    name_of(getattr(PluginOperations, attribute))
    for attribute, member in vars(PluginOperations).items()
    if isinstance(member, classmethod)
}


def operations_of(plugin: type[Plugin]) -> dict[str, str]:
    methods = {
        name: attribute
        for owner in reversed(plugin.__mro__)
        for attribute, member in vars(owner).items()
        if (name := name_of(member)) is not None
    }
    answered = {
        name: attribute
        for name, attribute in methods.items()
        if getattr_static(plugin, attribute) is not getattr_static(Plugin, attribute, None)
    }
    for name, attribute in answered.items():
        _refuse_unfit(plugin, attribute, name)
    return answered


def _refuse_unfit(plugin: type[Plugin], attribute: str, name: str) -> None:
    if not iscoroutinefunction(getattr(plugin, attribute)):
        needed = "a coroutine, defined with 'async def'"
    elif name in _OF_THE_TYPE and not isinstance(getattr_static(plugin, attribute), classmethod):
        needed = "a class method, defined with '@classmethod'"
    else:
        return
    raise TypeError(
        f"{plugin.__name__}.{attribute} answers the operation '{name}', so it has to be {needed}. "
        "Give a method that is not meant to answer it another name."
    )
