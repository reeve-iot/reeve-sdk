import asyncio
import json
import subprocess
import sys
from collections.abc import Callable, Mapping, Sequence
from typing import Any, get_args, is_typeddict

import pytest
from conftest import NATIVE, PYTHON, Pool

import reeve
from reeve import records

type Schema = Mapping[str, Any]

CONTRACT = json.loads((NATIVE / "operations.json").read_bytes())
RECORDS: Mapping[str, Schema] = CONTRACT["$defs"]
OF_THE_HOST: list[Schema] = [operation for operation in CONTRACT["operations"] if operation["direction"] == "host"]
OF_THE_PLUGIN: list[Schema] = [operation for operation in CONTRACT["operations"] if operation["direction"] == "plugin"]
EMPTY = {"$ref": "#/$defs/Empty"}


def method_of(operation: Schema) -> str:
    return operation["name"].replace(".", "_")


@pytest.mark.parametrize("operation", OF_THE_HOST, ids=method_of)
def test_the_host_has_a_method_for_the_operation(operation: Schema) -> None:
    asked: list[object] = []

    async def ask(name: str, request: Mapping[str, object] | None) -> object:
        asked.extend([name, request])
        return {"answer": name}

    request = None if operation["request"] == EMPTY else {"question": 1}
    method = getattr(reeve.Host(ask), method_of(operation))
    answer = asyncio.run(method() if request is None else method(request))
    assert asked == [operation["name"], request]
    assert answer == (None if operation["response"] == EMPTY else {"answer": operation["name"]})


def arguments_in(scope: str, scopes: Sequence[str]) -> list[str]:
    is_of_the_instance = scope == "instance"
    if len(scopes) == 2:
        return ["type", "Every" if is_of_the_instance else "NoneType", "Host", "dict"]
    return ["Every" if is_of_the_instance else "type", "Host", "dict"]


def test_a_plugin_answers_every_operation_it_overrides(pool_of: Callable[[str], Pool]) -> None:
    pool = pool_of("every.py")
    pool.wait("runs")
    assert {event.name for event in pool.seen if event.kind == "answers"} == {
        operation["name"] for operation in OF_THE_PLUGIN
    }
    pool.create()
    for operation in OF_THE_PLUGIN:
        name, scopes = operation["name"], operation["scopes"]
        for scope in scopes:
            pool.call(f"{name} {scope}", "1" if scope == "instance" else "", name)
            arguments = arguments_in(scope, scopes)
            answer = json.loads(pool.wait("ok", f"{name} {scope}").first)
            assert answer == {"method": method_of(operation), "arguments": arguments}


def test_a_plugin_that_overrides_nothing_answers_nothing(pool_of: Callable[[str], Pool]) -> None:
    pool = pool_of("nothing.py")
    pool.wait("runs")
    assert all(event.kind != "answers" for event in pool.seen)


@pytest.mark.parametrize(
    "module", ["reeve.records", "reeve.testing", "reeve.polling", "reeve.flows", "reeve._contract"]
)
def test_a_plugin_loads_only_what_it_imports(module: str) -> None:
    script = f"import reeve, sys; sys.exit('{module}' in sys.modules)"
    subprocess.run([sys.executable, "-c", script], cwd=PYTHON, check=True)


@pytest.mark.parametrize("name", RECORDS)
def test_a_record_has_the_members_of_its_schema(name: str) -> None:
    record, schema = getattr(records, name), RECORDS[name]
    if "enum" in schema:
        assert get_args(record.__value__) == tuple(schema["enum"])
    elif "oneOf" in schema:
        variants = [variant["$ref"].rpartition("/")[2] for variant in schema["oneOf"]]
        assert [variant.__name__ for variant in get_args(record.__value__)] == variants
    else:
        assert is_typeddict(record)
        required = set(schema.get("required", []))
        assert record.__required_keys__ == required
        assert record.__optional_keys__ == set(schema["properties"]) - required
