import json
import os
import queue
import subprocess
import sys
import threading
from collections.abc import Callable, Collection, Iterator, Mapping
from pathlib import Path
from typing import NamedTuple

import pytest

PYTHON = Path(__file__).parents[1]
NATIVE = PYTHON.parents[1] / "native"
FIELD, RECORD = "\x1f", "\x1e"
PATIENCE = 20


class Event(NamedTuple):
    kind: str
    name: str
    first: str
    second: str
    third: str


class Pool:
    """Plays Reeve: tells the stand-in of `libreeve.so.1` what to ask the plugin and reads what the plugin did."""

    def __init__(self, directory: Path, library: Path) -> None:
        reading, writing = os.pipe()
        self._process = subprocess.Popen(
            [sys.executable, "main.py"],
            cwd=directory,
            env={
                "LD_LIBRARY_PATH": str(library),
                "PYTHONPATH": str(PYTHON),
                "PYTHONDONTWRITEBYTECODE": "1",
                "STAND_IN_EVENTS": str(writing),
                **{name: value for name, value in os.environ.items() if name.startswith("COVERAGE_")},
            },
            stdin=subprocess.PIPE,
            stderr=subprocess.PIPE,
            text=True,
            pass_fds=[writing],
        )
        os.close(writing)
        self._events: queue.Queue[Event] = queue.Queue()
        self.seen: list[Event] = []
        self._reader = threading.Thread(target=self._read, args=[reading])
        self._reader.start()

    def _read(self, events: int) -> None:
        with open(events, encoding="utf-8") as stream:
            text = ""
            while part := os.read(stream.fileno(), 65536).decode():
                *records, text = (text + part).split(RECORD)
                for record in records:
                    self._events.put(Event(*record.split(FIELD)))

    def tell(self, *fields: str) -> None:
        assert self._process.stdin is not None
        self._process.stdin.write(FIELD.join(fields) + RECORD)
        self._process.stdin.flush()

    def wait(self, kind: str, name: str | None = None) -> Event:
        return self.wait_for_one([kind], name)

    def wait_for_one(self, kinds: Collection[str], name: str | None = None) -> Event:
        def fits(event: Event) -> bool:
            return event.kind in kinds and name in (None, event.name)

        found = next(filter(fits, self.seen), None)
        while found is None:
            event = self._events.get(timeout=PATIENCE)
            self.seen.append(event)
            found = event if fits(event) else None
        self.seen.remove(found)
        return found

    def create(self, instance: str = "1", **configuration: str) -> None:
        self.tell("create", instance, json.dumps({"address": "192.0.2.1"} | configuration))
        assert self.wait("created", instance).first == "ok"

    def call(self, call: str, instance: str, operation: str, request: str = "{}") -> None:
        self.tell(call, instance, operation, request)

    def end(self) -> tuple[int, str]:
        _, errors = self._process.communicate(timeout=PATIENCE)
        self._reader.join()
        while not self._events.empty():
            self.seen.append(self._events.get())
        return self._process.returncode, errors


@pytest.fixture(scope="session")
def library(tmp_path_factory: pytest.TempPathFactory) -> Path:
    directory = tmp_path_factory.mktemp("library")
    compile_c("stand_in.c", directory / "libreeve.so.1", "-shared", "-fPIC", "-pthread", "-Wl,-soname,libreeve.so.1")
    return directory


def compile_c(source: str, output: Path, *options: str) -> None:
    flags = ["-std=gnu17", "-Wall", "-Wextra", "-Werror", f"-I{NATIVE / 'include'}"]
    subprocess.run(["cc", *flags, *options, "-o", output, PYTHON / "tests" / source], check=True)


def field(name: str, kind: str) -> Mapping[str, object]:
    return {"name": name, "label": name, "type": kind, "required": False, "sensitive": False}


@pytest.fixture
def pool_of(library: Path, tmp_path: Path) -> Iterator[Callable[[str], Pool]]:
    pools: list[Pool] = []

    def run(plugin: str) -> Pool:
        (tmp_path / "main.py").write_text((PYTHON / "tests" / "plugins" / plugin).read_text())
        fields = [field("address", "Text"), field("port", "Integer"), field("secure", "Boolean")]
        declared = {"schemaVersion": 1, "factory": {"configurationSchema": fields}, "parts": {}}
        (tmp_path / "reeve-native.json").write_text(json.dumps({"pluginTypeId": "lamp", "declared": declared}))
        pools.append(Pool(tmp_path, library))
        return pools[-1]

    yield run
    for pool in pools:
        pool.end()


@pytest.fixture
def pool(pool_of: Callable[[str], Pool]) -> Pool:
    pool = pool_of("lamp.py")
    pool.wait("runs")
    return pool
