import json
import re
import subprocess
import sys
import tomllib
from collections.abc import Generator
from contextlib import contextmanager
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from importlib.metadata import version
from pathlib import Path
from threading import Thread

import pytest
from conftest import PluginProject
from index import add_wheel

from reeve_plugin_dev import new
from reeve_plugin_dev.cli import main

VERSION = version("reeve-plugin-dev")


@pytest.fixture
def index(plugin: PluginProject, monkeypatch: pytest.MonkeyPatch) -> Path:
    """The index `uv` asks when nothing names another one, with the tools for the tests of a plugin."""
    monkeypatch.setenv("UV_DEFAULT_INDEX", plugin.index.as_uri())
    for name in ("pyright", "ruff"):
        add_wheel(plugin.index, name, "py3-none-any")
    add_wheel(plugin.index, "pytest", "py3-none-any", version="9.0")
    return plugin.index


def add_reeve(index: Path, origin: str) -> list[Path]:
    for name, module in (("reeve_plugin", "reeve"), ("reeve_plugin_dev", "reeve_plugin_dev")):
        add_wheel(index, name, "py3-none-any", {f"{module}/__init__.py": f"origin = '{origin}'"}, version=VERSION)
    return [*index.glob("reeve-plugin*/*.whl")]


def add_release(index: Path, directory: Path) -> Path:
    """Puts the wheels of a release into a directory, and packages of somebody else with their names into the index."""
    directory.mkdir(parents=True)
    for wheel in add_reeve(index, "the release"):
        wheel.rename(directory / wheel.name)
    add_reeve(index, "somebody else")
    return directory


@contextmanager
def served(directory: Path) -> Generator[str]:
    with ThreadingHTTPServer(("127.0.0.1", 0), partial(SimpleHTTPRequestHandler, directory=str(directory))) as server:
        Thread(target=server.serve_forever).start()
        try:
            yield f"http://127.0.0.1:{server.server_port}"
        finally:
            server.shutdown()


@pytest.fixture
def releases(index: Path, tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> Generator[None]:
    """The releases of the SDK, with the one of the command."""
    add_release(index, tmp_path / "releases" / f"v{VERSION}")
    monkeypatch.delenv("UV_OFFLINE")
    with served(tmp_path / "releases") as address:
        monkeypatch.setattr(new, "RELEASES", address)
        yield


def builds(directory: Path) -> bool:
    return main(["build", "--project", str(directory), "--out", str(directory / "build")]) == 0


def reported(tool: str, *arguments: str, directory: Path) -> set[Path]:
    """The files named `wrong.py` that a check finds something in, run without Git around the plugin."""
    command = [sys.executable, "-m", tool, *arguments, "."]
    output = subprocess.run(command, cwd=directory, capture_output=True, text=True, check=False).stdout
    return {directory / path for path in re.findall(r"[\w./-]*wrong\.py", output)}


def origin(directory: Path) -> str:
    return (directory / "build/linux-x64/packages/reeve/__init__.py").read_text()


@pytest.mark.usefixtures("releases")
def test_a_new_plugin_is_named_after_its_directory_and_builds(tmp_path: Path) -> None:
    directory = tmp_path / "plugins" / "acme-lamp"

    assert main(["new", str(directory)]) == 0

    manifest = json.loads((directory / "reeve-plugin.json").read_text())
    assert (manifest["pluginTypeId"], manifest["displayName"]) == ("acme-lamp", "Acme Lamp")
    assert manifest["declared"]["factory"]["displayName"] == "Acme Lamp"
    assert builds(directory)
    built = directory / "build/linux-arm64"
    assert {path.name for path in built.glob("*.py")} == {"lamp.py", "main.py"}
    assert (built / f"packages/reeve_plugin-{VERSION}.dist-info").is_dir()
    assert not (built / "packages/reeve_plugin_dev").exists()


@pytest.mark.usefixtures("releases")
def test_the_checks_of_a_new_plugin_pass_over_what_it_built_and_packed(tmp_path: Path) -> None:
    directory = tmp_path / "acme-lamp"
    assert main(["new", str(directory)]) == 0
    own = directory / "acme" / "build" / "wrong.py"
    for file in (own, directory / "build/linux-x64/packages/wrong.py", directory / "reeve-plugin-pack/x64/wrong.py"):
        file.parent.mkdir(parents=True)
        file.write_text("import os\nnumber: int = ''\n")

    assert reported("ruff", "check", "--output-format=concise", directory=directory) == {own}
    assert reported("ruff", "format", "--check", directory=directory) == {own}
    assert reported("pyright", directory=directory) == {own}


@pytest.mark.usefixtures("releases")
def test_the_packages_come_from_the_release_of_the_command_and_not_from_an_index(tmp_path: Path) -> None:
    directory = tmp_path / "acme-lamp"

    assert main(["new", str(directory)]) == 0

    assert builds(directory)
    assert origin(directory) == "origin = 'the release'"
    lock = tomllib.loads((directory / "uv.lock").read_text())
    sources = {package["name"]: package["source"] for package in lock["package"]}
    assert all("url" in sources[name] for name in ("reeve-plugin", "reeve-plugin-dev"))


def test_the_packages_can_come_from_a_directory(index: Path, tmp_path: Path) -> None:
    directory = tmp_path / "acme-lamp"

    assert main(["new", str(directory), "--packages", str(add_release(index, tmp_path / "release"))]) == 0

    assert builds(directory)
    assert origin(directory) == "origin = 'the release'"


def test_the_packages_can_come_from_an_address(index: Path, tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.delenv("UV_OFFLINE")
    directory = tmp_path / "acme-lamp"
    with served(add_release(index, tmp_path / "release")) as address:
        assert main(["new", str(directory), "--packages", address]) == 0
        assert builds(directory)

    assert origin(directory) == "origin = 'the release'"


@pytest.mark.usefixtures("releases")
def test_an_empty_directory_is_filled(tmp_path: Path) -> None:
    directory = tmp_path / "acme-lamp"
    directory.mkdir()

    assert main(["new", str(directory)]) == 0

    assert (directory / "main.py").is_file()


def test_a_directory_with_something_in_it_is_left_alone(tmp_path: Path, capsys: pytest.CaptureFixture[str]) -> None:
    directory = tmp_path / "acme-lamp"
    directory.mkdir()
    (directory / "notes.txt").write_text("mine")

    assert main(["new", str(directory)]) == 1

    assert "is not empty" in capsys.readouterr().err
    assert [path.name for path in directory.iterdir()] == ["notes.txt"]


@pytest.mark.parametrize("name", ["acme:lamp", " lamp", "Lamp", "acme--lamp", "3d-printer", "lampe-groß"])
def test_a_name_that_no_plugin_can_have_is_refused(
    tmp_path: Path, capsys: pytest.CaptureFixture[str], name: str
) -> None:
    assert main(["new", str(tmp_path / name)]) == 1

    assert f"'{name}' cannot be the pluginTypeId" in capsys.readouterr().err
    assert not (tmp_path / name).exists()


def test_packages_that_are_nowhere_leave_no_half_made_plugin(
    index: Path, tmp_path: Path, capsys: pytest.CaptureFixture[str]
) -> None:
    add_reeve(index, "somebody else")
    directory = tmp_path / "acme-lamp"

    assert main(["new", str(directory)]) == 1

    assert "--packages" in capsys.readouterr().err
    assert not directory.exists()
