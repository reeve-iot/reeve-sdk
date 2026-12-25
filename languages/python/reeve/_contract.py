import json
import re
from base64 import b64decode
from collections.abc import Mapping
from datetime import datetime
from pathlib import Path
from typing import Any, TypeGuard

type Schema = Mapping[str, Any]

_CONTRACT = json.loads(Path(__file__).with_name("_contract.json").read_bytes())
_RECORDS: Mapping[str, Schema] = _CONTRACT["$defs"]
OPERATIONS: Mapping[str, Schema] = _CONTRACT["operations"]
ERROR_DETAILS: Mapping[str, Schema] = _CONTRACT["errorDetails"]
FACTS: Schema = {"$ref": "#/$defs/NativePluginFacts"}

_WHOLE_NUMBERS = {"uint8": (0, 2**8 - 1), "int32": (-(2**31), 2**31 - 1), "int64": (-(2**63), 2**63 - 1)}
_UUID = re.compile(r"[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}", re.IGNORECASE)
_TIME = re.compile(r"\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(\.\d+)?(Z|[+-]\d\d:\d\d)")


class Mismatch(Exception):
    pass


def check(schema: Schema, value: object, path: str = "") -> None:
    match schema:
        case {"$ref": name}:
            check(_RECORDS[name.rpartition("/")[2]], value, path)
        case {"discriminator": {"propertyName": tag, "mapping": kinds}}:
            kind = _object(value, path).get(tag)
            if kind not in list(kinds):
                raise _mismatch(kind, f"one of {', '.join(kinds)}", _member(path, tag))
            check({"$ref": kinds[kind]}, value, path)
        case {"anyOf": [inner, {"type": "null"}]}:
            if value is not None:
                check(inner, value, path)
        case {"properties": members}:
            _check_record(members, schema, _object(value, path), path)
        case {"type": "object"}:
            names, values = schema.get("propertyNames", {}), schema["additionalProperties"]
            for name, member in _object(value, path).items():
                check(names, name, path)
                check({} if values is True else values, member, _member(path, name))
        case {"type": "array", "items": items}:
            if not _is_list(value):
                raise _mismatch(value, "a list", path)
            for index, item in enumerate(value):
                check(items, item, f"{path}[{index}]")
        case _:
            if (expected := _expected(schema, value)) is not None:
                raise _mismatch(value, expected, path)


def _check_record(members: Mapping[str, Schema], schema: Schema, value: Mapping[str, object], path: str) -> None:
    required = schema.get("required", [])
    for name in required:
        if name not in value:
            raise Mismatch(f"'{_member(path, name)}' is missing.")
    for name, member in value.items():
        if name not in members:
            raise Mismatch(f"'{_member(path, name)}' is not a member of the record.")
        may_be_null = name not in required and "default" not in members[name]
        if member is not None or not may_be_null:
            check(members[name], member, _member(path, name))


def _expected(schema: Schema, value: object) -> str | None:
    match schema:
        case {"const": expected}:
            return None if value == expected else json.dumps(expected)
        case {"enum": values}:
            return None if value in values else f"one of {', '.join(values)}"
        case {"type": "boolean"}:
            return None if isinstance(value, bool) else "true or false"
        case {"type": "integer", "format": size}:
            low, high = _WHOLE_NUMBERS[size]
            fits = isinstance(value, int) and not isinstance(value, bool) and low <= value <= high
            return None if fits else f"a whole number from {low} to {high}"
        case {"type": "number"}:
            return None if isinstance(value, int | float) and not isinstance(value, bool) else "a number"
        case {"type": "string"}:
            return _expected_text(schema, value) if isinstance(value, str) else "text"
        case _:
            return None


def _expected_text(schema: Schema, text: str) -> str | None:
    match schema:
        case {"format": "uuid"}:
            return None if _UUID.fullmatch(text) else "a UUID"
        case {"format": "date-time"}:
            return None if _is_time(text) else "a time with its offset, such as 2026-01-31T12:00:00Z"
        case {"contentEncoding": "base64"}:
            return None if _is_base64(text) else "bytes in base64"
        case _:
            return None


def _is_time(text: str) -> bool:
    try:
        datetime.fromisoformat(text)
    except ValueError:
        return False
    return _TIME.fullmatch(text) is not None


def _is_base64(text: str) -> bool:
    try:
        b64decode(text, validate=True)
    except ValueError:
        return False
    return True


def _is_object(value: object) -> TypeGuard[dict[str, object]]:
    return isinstance(value, dict)


def _is_list(value: object) -> TypeGuard[list[object]]:
    return isinstance(value, list)


def _object(value: object, path: str) -> dict[str, object]:
    if not _is_object(value):
        raise _mismatch(value, "an object", path)
    return value


def _member(path: str, name: str) -> str:
    return f"{path}.{name}" if path else name


def _mismatch(value: object, expected: str, path: str) -> Mismatch:
    place = f"'{path}'" if path else "The record"
    return Mismatch(f"{place} is {json.dumps(value, ensure_ascii=False)}, not {expected}.")
