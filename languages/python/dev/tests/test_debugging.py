import base64
import csv
import ctypes
import hashlib
import struct
import subprocess
from collections.abc import Callable
from pathlib import Path

import pytest
from conftest import PluginProject
from index import add_wheel

SOURCE = "static int half(int n) { return n / 2; }\nint answer(void) { return half(84); }\n"
OWN_SECTION = '__asm__(".section .payload,\\"\\",@progbits\\n.ascii \\"read by the package\\"\\n.previous");\n'
MODULE = "packages/fast/speed.so"

FIRST_SECTIONS = 40
SECTION_SIZE = 64


def compiled(directory: Path, source: str = SOURCE, *options: str) -> bytes:
    (directory / "speed.c").write_text(source)
    subprocess.run(
        ["gcc", "-g", *(options or ("-shared", "-fPIC")), "-o", "speed.so", "speed.c"], cwd=directory, check=True
    )
    return (directory / "speed.so").read_bytes()


def built(plugin: PluginProject, module: bytes) -> bytes:
    for platform in ("x86_64", "aarch64"):
        files: dict[str, str | bytes] = {"fast/__init__.py": "", "fast/speed.so": module}
        add_wheel(plugin.index, "fast", f"cp39-abi3-manylinux_2_17_{platform}", files)
    plugin.write({"minimum": "3.13"}, "fast")
    plugin.lock()
    plugin.build()
    x64, arm64 = ((plugin.out / platform / MODULE).read_bytes() for platform in ("linux-x64", "linux-arm64"))
    assert x64 == arm64
    return x64


def readelf(file: Path, *options: str) -> str:
    result = subprocess.run(["readelf", "--wide", *options, file], capture_output=True, text=True, check=True)
    assert result.stderr == ""
    return result.stdout


def segments(module: bytes) -> list[bytes]:
    count = struct.unpack_from("<H", module, 56)[0]
    headers = [struct.unpack_from("<IIQQQQQQ", module, 64 + 56 * n) for n in range(count)]
    return [module[max(offset, 64) : offset + size] for _, _, offset, _, _, size, _, _ in headers]


def test_a_compiled_module_works_without_what_only_a_debugger_reads(plugin: PluginProject, tmp_path: Path) -> None:
    before = compiled(tmp_path)

    after = built(plugin, before)

    module = plugin.out / "linux-x64" / MODULE
    assert ctypes.CDLL(str(module)).answer() == 42
    assert segments(after) == segments(before)
    readelf(module, "--all")
    for options in (("--program-headers",), ("--dyn-syms",), ("--dynamic",), ("--relocs",), ("--notes",)):
        assert readelf(module, *options) == readelf(tmp_path / "speed.so", *options)
    assert all(name in before and name not in after for name in (b"speed.c", b"half"))
    assert len(after) < len(before)


def test_the_record_of_a_package_describes_the_smaller_module(plugin: PluginProject, tmp_path: Path) -> None:
    module = built(plugin, compiled(tmp_path))

    with (plugin.out / "linux-x64/packages/fast-1.0.dist-info/RECORD").open(newline="") as file:
        record = {name: (digest, size) for name, digest, size in csv.reader(file)}
    digest = base64.urlsafe_b64encode(hashlib.sha256(module).digest()).rstrip(b"=").decode()
    assert record["fast/speed.so"] == (f"sha256={digest}", str(len(module)))


def test_a_module_without_debug_information_stays_as_it_is(plugin: PluginProject, tmp_path: Path) -> None:
    once = built(plugin, compiled(tmp_path))

    (tmp_path / "again").mkdir()
    again = PluginProject(tmp_path / "again", plugin.capture)
    assert built(again, once) == once


def _with_a_loaded_part_behind(module: bytes) -> bytes:
    changed = bytearray(module)
    sections = struct.unpack_from("<Q", module, FIRST_SECTIONS)[0]
    count = struct.unpack_from("<H", module, 60)[0]
    last_loaded = max(n for n in range(count) if module[sections + SECTION_SIZE * n + 8] & 2)
    struct.pack_into("<Q", changed, sections + SECTION_SIZE * (last_loaded + 1) + 24, 64)
    return bytes(changed)


UNEXPECTED: dict[str, Callable[[bytes], bytes]] = {
    "32 bits": lambda module: module[:4] + b"\1" + module[5:],
    "big endian": lambda module: module[:5] + b"\2" + module[6:],
    "something behind the end": lambda module: module + b"data the package appended",
    "cut off": lambda module: module[:-100],
    "only a beginning": lambda module: module[:20],
    "loaded parts behind the others": _with_a_loaded_part_behind,
}


@pytest.mark.parametrize("form", UNEXPECTED)
def test_a_module_of_an_unexpected_form_stays_as_it_is(plugin: PluginProject, tmp_path: Path, form: str) -> None:
    module = UNEXPECTED[form](compiled(tmp_path))

    assert built(plugin, module) == module


@pytest.mark.parametrize(("source", "options"), [(OWN_SECTION + SOURCE, ()), (SOURCE, ("-c",))])
def test_a_file_with_sections_that_others_read_stays_as_it_is(
    plugin: PluginProject, tmp_path: Path, source: str, options: tuple[str, ...]
) -> None:
    module = compiled(tmp_path, source, *options)

    assert built(plugin, module) == module
