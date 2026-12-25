import json
import subprocess
import sys
from pathlib import Path

import pytest

from reeve_plugin_dev import build
from reeve_plugin_dev.cli import main


class PluginProject:
    """A plugin in a directory, with an index of wheels beside it."""

    def __init__(self, root: Path, capture: pytest.CaptureFixture[str]) -> None:
        self.root = root / "plugin"
        self.index = root / "wheels"
        self.out = self.root / "build"
        self._capture = capture
        self.root.mkdir()
        self.index.mkdir()
        (self.root / "main.py").write_text("import lamp\n")

    def write(self, python: dict[str, object], *dependencies: str, more: str = "", requires: str = ">=3.12") -> None:
        (self.root / "reeve-plugin.json").write_text(json.dumps({"executable": "python-plugin", "python": python}))
        (self.root / "pyproject.toml").write_text(
            f'[project]\nname = "plugin"\nversion = "1.0"\nrequires-python = "{requires}"\n'
            f"dependencies = {json.dumps(dependencies)}\n"
            f'[tool.uv]\npackage = false\nindex = [{{ url = "{self.index.as_uri()}", default = true }}]\n{more}'
        )

    def lock(self) -> None:
        subprocess.run(["uv", "lock", "--quiet"], cwd=self.root, check=True)

    def build(self) -> None:
        assert main(["build", "--project", str(self.root), "--out", str(self.out)]) == 0, self._capture.readouterr().err

    def refusal(self) -> str:
        assert main(["build", "--project", str(self.root), "--out", str(self.out)]) == 1
        assert not (self.out / "linux-x64").exists()
        return self._capture.readouterr().err

    def files(self, platform: str) -> set[str]:
        directory = self.out / platform
        return {str(file.relative_to(directory)) for file in directory.rglob("*") if file.is_file()}


@pytest.fixture
def plugin(tmp_path: Path, monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str]) -> PluginProject:
    launchers = tmp_path / "launchers"
    for platform in ("linux-x64", "linux-arm64"):
        (launchers / platform).mkdir(parents=True)
        (launchers / platform / "python-plugin").write_text(f"launcher for {platform}")
    monkeypatch.setattr(build, "LAUNCHERS", launchers)
    monkeypatch.setenv("UV_OFFLINE", "1")
    monkeypatch.setenv("UV_CACHE_DIR", str(tmp_path / "cache"))
    monkeypatch.setenv("UV_PYTHON", sys.executable)
    return PluginProject(tmp_path, capsys)
