from collections.abc import Mapping
from typing import Any

from ._errors import PluginError

_FLAGS = {"true": True, "false": False}


def declared_fields(build: Mapping[str, Any]) -> dict[str, str]:
    factory = build["declared"]["factory"]
    return {field["name"]: field["type"] for field in factory["configurationSchema"]} if factory else {}


def typed(texts: Mapping[str, str], fields: Mapping[str, str]) -> dict[str, Any]:
    return dict(texts) | {name: _value(name, kind, texts.get(name)) for name, kind in fields.items()}


def _value(name: str, kind: str, text: str | None) -> int | bool | str | None:
    if not text:
        return None
    try:
        match kind:
            case "Integer":
                return int(text)
            case "Boolean":
                return _FLAGS[text.lower()]
            case _:
                return text
    except (KeyError, ValueError):
        expected = "a whole number" if kind == "Integer" else "true or false"
        raise PluginError(f"The configuration field '{name}' is not {expected}.") from None
