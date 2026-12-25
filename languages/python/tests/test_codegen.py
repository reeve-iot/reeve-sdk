import json
import shutil
import subprocess
import sys
from pathlib import Path

import pytest
from conftest import NATIVE, PYTHON


@pytest.fixture
def python(tmp_path: Path) -> Path:
    python = tmp_path / "languages" / "python"
    shutil.copytree(PYTHON / "codegen", python / "codegen", ignore=shutil.ignore_patterns("__pycache__"))
    (python / "reeve").mkdir()
    for name in ["records.py", "_operations.py", "_contract.json"]:
        shutil.copy(PYTHON / "reeve" / name, python / "reeve")
    (tmp_path / "native").mkdir()
    shutil.copy(NATIVE / "operations.json", tmp_path / "native")
    return python


def codegen(python: Path, command: str) -> tuple[int, str]:
    done = subprocess.run([sys.executable, "codegen", command], cwd=python, stderr=subprocess.PIPE, text=True)
    return done.returncode, done.stderr


def test_the_generated_files_are_current(python: Path) -> None:
    assert codegen(python, "check") == (0, "")


def test_the_check_fails_until_the_files_follow_the_contract(python: Path) -> None:
    source = python.parents[1] / "native" / "operations.json"
    contract = json.loads(source.read_bytes())
    contract["$defs"]["HealthReport"]["properties"]["mood"] = {"type": "string"}
    source.write_text(json.dumps(contract))
    status, errors = codegen(python, "check")
    assert status == 1
    assert "records.py is out of date" in errors
    assert "_contract.json is out of date" in errors
    assert "_operations.py" not in errors
    assert codegen(python, "generate") == (0, "")
    assert codegen(python, "check") == (0, "")


def test_the_words_of_a_description_stay_whole(python: Path) -> None:
    source = python.parents[1] / "native" / "operations.json"
    contract = json.loads(source.read_bytes())
    long, hyphenated = "`" + "/".join(["availability.minimum"] * 6) + "`", f"{'far' * 34} brightness-first"
    contract["$defs"]["HealthReport"]["description"] = f"{long} {hyphenated}"
    source.write_text(json.dumps(contract))
    assert codegen(python, "generate") == (0, "")
    generated = (python / "reeve" / "records.py").read_text()
    assert long in generated
    assert "brightness-first" in generated
