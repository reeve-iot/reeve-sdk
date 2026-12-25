import ctypes
import subprocess
from pathlib import Path

from conftest import compile_c

from reeve._library import Table


def test_the_table_has_the_layout_of_the_header(tmp_path: Path) -> None:
    compile_c("layout.c", tmp_path / "layout")
    printed = subprocess.run([tmp_path / "layout"], check=True, capture_output=True, text=True).stdout
    members = [(name, getattr(Table, name)) for name, *_ in Table._fields_]
    layout = [f"{name} {member.offset} {member.size}" for name, member in members]
    assert printed.splitlines() == [*layout, f"reeve_plugin 0 {ctypes.sizeof(Table)}"]
