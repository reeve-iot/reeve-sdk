"""The devices of a plugin: what they are, what they report and what they are told.

A `Device` is one thing that a person names, such as a lamp or a thermostat. `reeve.polling` reports the devices of a
plugin and brings them their commands. A plugin that does this by itself can use the functions alone.
"""

from __future__ import annotations

import re
from abc import ABC, abstractmethod
from collections.abc import Mapping, Sequence
from typing import TYPE_CHECKING, TypedDict, cast

from ._errors import PluginError

if TYPE_CHECKING:
    from .records import (
        CanonicalDevice,
        ColorValue,
        DeviceCommand,
        DiscoveredEnumFeature,
        DiscoveredNumericFeature,
        DiscoveredToggleFeature,
        TypedDiscoveredDevice,
    )

__all__ = ["Device", "Identity", "Value", "channel_of", "enum", "number", "toggle", "values_of"]

type Value = bool | float | str | list[str] | ColorValue
"""A value of a command: a `bool` for a `Toggle`, a number for a `Number`, text for an `Enum`, an `OpenEnum` and a
`Text`, a list of tokens for a `TokenSet` and a `ColorValue` for a `Color`.
"""

_MEMBERS = {
    "Toggle": "boolValue",
    "Number": "numberValue",
    "Enum": "tokenValue",
    "OpenEnum": "textValue",
    "Text": "textValue",
    "TokenSet": "tokensValue",
    "Color": "colorValue",
}


class Identity(TypedDict):
    """The members that name a device, in its description and in its state."""

    sourceId: str
    friendlyName: str


class Device(ABC):
    """A device of the plugin, with an id that stays the same for good and the name that people see.

    class Lamp(Device):
        def description(self) -> DiscoveredLightDevice:
            return {"deviceKind": "light", **self.identity, "state": toggle("on", "Power", controllable=True)}

        def state(self) -> LightDevice:
            return {"type": "Light", **self.identity, "online": True, "isOn": self.is_on}

        async def command(self, values: Mapping[str, Value]) -> None:
            for key, value in values.items():
                match key, value:
                    case "light.isOn", bool(is_on):
                        await self.switch(is_on)
                    case _:
                        raise self.cannot_set(key)
    """

    def __init__(self, source_id: str, name: str) -> None:
        self.source_id = source_id
        self.name = name

    @property
    def identity(self) -> Identity:
        """The members of `description` and `state` that name the device."""
        return {"sourceId": self.source_id, "friendlyName": self.name}

    @abstractmethod
    def description(self) -> TypedDiscoveredDevice:
        """What the device is and what it can do, as `device.discovered` takes it."""

    @abstractmethod
    def state(self) -> CanonicalDevice:
        """The whole state of the device, in a new record each time. What it leaves out or has as `None` is unknown.

        With `online` false the device is reported as not reachable, and the rest of the state is not looked at.
        """

    async def command(self, values: Mapping[str, Value]) -> None:
        """Carries a command out. `values` has the value for each capability key, such as `light.brightness`."""
        raise PluginError(f"{self.name} takes no commands.", "NOT_SUPPORTED")

    def cannot_set(self, key: str) -> PluginError:
        """The failure to raise for a key, or a value of it, that the device does not take."""
        return PluginError(f"{key} cannot be set like this on {self.name}.", "NOT_SUPPORTED")


def values_of(command: DeviceCommand) -> dict[str, Value]:
    """The values of a command by capability key, in their order, as Python values."""
    values: dict[str, Value] = {}
    for value in command["values"]:
        content = value.get(_MEMBERS.get(value["kind"], ""))
        if content is None:
            raise PluginError(f"{value['key']} has no value of a kind that the plugin knows.", "NOT_SUPPORTED")
        values[value["key"]] = cast("Value", content)
    return values


def channel_of(key: str) -> tuple[str, int | None]:
    """The key without the number of its channel, and that number.

    `switch.channels[1].isOn` gives `("switch.channels[].isOn", 1)`, and a key without a channel itself and `None`.
    """
    number = re.search(r"\[(\d+)\]", key)
    return (key, None) if number is None else (key.replace(number[0], "[]", 1), int(number[1]))


def toggle(key: str, name: str, *, controllable: bool = False) -> DiscoveredToggleFeature:
    """Describes a capability that is on or off. `key` is the name that the device itself has for it."""
    return {"stateKey": key, "displayName": name, "isControllable": controllable}


def number(
    key: str,
    name: str,
    *,
    controllable: bool = False,
    minimum: float | None = None,
    maximum: float | None = None,
    step: float | None = None,
    unit: str | None = None,
) -> DiscoveredNumericFeature:
    """Describes a capability that is a number. `key` is the name that the device itself has for it."""
    return {
        "stateKey": key,
        "displayName": name,
        "isControllable": controllable,
        "minValue": minimum,
        "maxValue": maximum,
        "step": step,
        "unit": unit,
    }


def enum(key: str, name: str, values: Sequence[str], *, controllable: bool = False) -> DiscoveredEnumFeature:
    """Describes a capability that is one of `values`. `key` is the name that the device itself has for it."""
    return {"stateKey": key, "displayName": name, "isControllable": controllable, "allowedValues": list(values)}
