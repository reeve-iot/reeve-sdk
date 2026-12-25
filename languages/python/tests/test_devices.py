import asyncio

import pytest

import reeve
from reeve._contract import check
from reeve.devices import Device, channel_of, enum, values_of
from reeve.records import ColorValue, DiscoveredVacuumDevice, VacuumDevice

RED: ColorValue = {"red": 255, "green": 0, "blue": 0}


class Vacuum(Device):
    def description(self) -> DiscoveredVacuumDevice:
        return {"deviceKind": "vacuum", **self.identity, "activity": enum("mode", "Activity", ("Docked", "Cleaning"))}

    def state(self) -> VacuumDevice:
        return {"type": "Vacuum", **self.identity, "online": True, "activity": "Docked"}


def test_a_device_of_a_choice_of_values_is_described_as_reeve_reads_it() -> None:
    check({"$ref": "#/$defs/DiscoveredVacuumDevice"}, Vacuum("vacuum", "Vacuum").description())


def test_a_device_without_commands_refuses_them() -> None:
    with pytest.raises(reeve.PluginError, match=r"^Vacuum takes no commands\.$") as refused:
        asyncio.run(Vacuum("vacuum", "Vacuum").command({"vacuum.command": "start"}))
    assert refused.value.code == "NOT_SUPPORTED"


def test_the_values_of_a_command_are_python_values_by_their_kind() -> None:
    values = values_of(
        {
            "deviceType": "Light",
            "values": [
                {"key": "light.isOn", "kind": "Toggle", "boolValue": False, "numberValue": None},
                {"key": "light.brightness", "kind": "Number", "numberValue": 0},
                {"key": "climate.mode", "kind": "Enum", "tokenValue": "heat"},
                {"key": "light.effect", "kind": "OpenEnum", "textValue": "rainbow"},
                {"key": "climate.workdaysSchedule", "kind": "Text", "textValue": ""},
                {"key": "vacuum.rooms", "kind": "TokenSet", "tokensValue": []},
                {"key": "light.color", "kind": "Color", "colorValue": RED},
            ],
        }
    )
    assert list(values.items()) == [
        ("light.isOn", False),
        ("light.brightness", 0),
        ("climate.mode", "heat"),
        ("light.effect", "rainbow"),
        ("climate.workdaysSchedule", ""),
        ("vacuum.rooms", []),
        ("light.color", RED),
    ]


def test_a_value_of_a_kind_that_the_package_does_not_know_is_refused() -> None:
    with pytest.raises(reeve.PluginError, match=r"light\.isOn has no value") as refused:
        values_of({"deviceType": "Light", "values": [{"key": "light.isOn", "kind": "Channel"}]})
    assert refused.value.code == "NOT_SUPPORTED"


def test_the_number_of_a_channel_is_read_from_its_key() -> None:
    assert channel_of("switch.channels[12].isOn") == ("switch.channels[].isOn", 12)
    assert channel_of("light.isOn") == ("light.isOn", None)
