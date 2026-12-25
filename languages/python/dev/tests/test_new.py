import json
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from importlib.metadata import version
from pathlib import Path
from threading import Thread

import pytest
from conftest import PluginProject
from index import add_wheel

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


def add_reeve(index: Path) -> list[Path]:
    for name, module in (("reeve_plugin", "reeve"), ("reeve_plugin_dev", "reeve_plugin_dev")):
        add_wheel(index, name, "py3-none-any", {f"{module}/__init__.py": ""}, version=VERSION)
    return [*index.glob("reeve-plugin*/*.whl")]


def moved(wheels: list[Path], directory: Path) -> Path:
    directory.mkdir()
    for wheel in wheels:
        wheel.rename(directory / wheel.name)
    return directory


def builds(directory: Path) -> bool:
    return main(["build", "--project", str(directory), "--out", str(directory / "build")]) == 0


def test_a_new_plugin_is_named_after_its_directory_and_builds(index: Path, tmp_path: Path) -> None:
    add_reeve(index)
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


def test_the_packages_can_come_from_a_directory(index: Path, tmp_path: Path) -> None:
    directory = tmp_path / "acme-lamp"

    assert main(["new", str(directory), "--packages", str(moved(add_reeve(index), tmp_path / "release"))]) == 0

    assert builds(directory)
    assert (directory / "build/linux-x64/packages/reeve/__init__.py").is_file()


def test_the_packages_can_come_from_an_address(index: Path, tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.delenv("UV_OFFLINE")
    files = moved(add_reeve(index), tmp_path / "release")
    directory = tmp_path / "acme-lamp"
    with ThreadingHTTPServer(("127.0.0.1", 0), partial(SimpleHTTPRequestHandler, directory=str(files))) as server:
        Thread(target=server.serve_forever).start()
        try:
            assert main(["new", str(directory), "--packages", f"http://127.0.0.1:{server.server_port}"]) == 0
            assert builds(directory)
        finally:
            server.shutdown()

    assert (directory / "build/linux-x64/packages/reeve/__init__.py").is_file()


def test_an_empty_directory_is_filled(index: Path, tmp_path: Path) -> None:
    add_reeve(index)
    directory = tmp_path / "acme-lamp"
    directory.mkdir()

    assert main(["new", str(directory)]) == 0

    assert (directory / "main.py").is_file()


def test_a_directory_with_something_in_it_is_left_alone(
    index: Path, tmp_path: Path, capsys: pytest.CaptureFixture[str]
) -> None:
    add_reeve(index)
    directory = tmp_path / "acme-lamp"
    directory.mkdir()
    (directory / "notes.txt").write_text("mine")

    assert main(["new", str(directory)]) == 1

    assert "is not empty" in capsys.readouterr().err
    assert [path.name for path in directory.iterdir()] == ["notes.txt"]


@pytest.mark.parametrize("name", ["acme:lamp", " lamp", "Lamp", "acme--lamp", "3d-printer", "lampe-groß"])
def test_a_name_that_no_plugin_can_have_is_refused(
    index: Path, tmp_path: Path, capsys: pytest.CaptureFixture[str], name: str
) -> None:
    add_reeve(index)

    assert main(["new", str(tmp_path / name)]) == 1

    assert f"'{name}' cannot be the pluginTypeId" in capsys.readouterr().err
    assert not (tmp_path / name).exists()


def test_packages_that_are_nowhere_leave_no_half_made_plugin(
    index: Path, tmp_path: Path, capsys: pytest.CaptureFixture[str]
) -> None:
    directory = tmp_path / "acme-lamp"

    assert main(["new", str(directory)]) == 1

    assert "--packages" in capsys.readouterr().err
    assert not directory.exists()
