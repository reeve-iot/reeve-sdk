import base64
import csv
import hashlib
import re
import shutil
from dataclasses import dataclass
from email.message import Message
from email.parser import Parser
from functools import cached_property
from pathlib import Path, PurePosixPath

from .debugging import without_debug_information

_ABOUT_THE_INSTALLATION = {"INSTALLER", "REQUESTED", "direct_url.json", "uv_build.json", "uv_cache.json"}


@dataclass(frozen=True)
class Distribution:
    """One installed package and the files of it a plugin needs."""

    root: Path
    information: Path
    files: list[str]

    @cached_property
    def metadata(self) -> Message:
        return Parser().parsestr((self.information / "METADATA").read_text(encoding="utf-8"), headersonly=True)

    @property
    def name(self) -> str:
        return self.metadata["Name"]

    @property
    def version(self) -> str:
        return self.metadata["Version"]

    @property
    def tags(self) -> list[str]:
        """The tags of the wheel the package comes from, such as `cp314-cp314-manylinux_2_17_x86_64`."""
        return re.findall(r"^Tag: (.+)$", (self.information / "WHEEL").read_text(encoding="utf-8"), re.MULTILINE)

    @property
    def size(self) -> int:
        return sum((self.root / file).stat().st_size for file in self.files)

    def copy_to(self, directory: Path) -> None:
        for file in self.files:
            target = directory / file
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy(self.root / file, target)


def read_distributions(root: Path) -> dict[str, Distribution]:
    """Reads what is installed in a directory, without programs, tests, type stubs and notes about the installation.

    The compiled modules lose their debug information, and the `RECORD` of the package states what they are then.
    """
    return {information.name: _read(root, information) for information in sorted(root.glob("*.dist-info"))}


def _read(root: Path, information: Path) -> Distribution:
    record = information / "RECORD"
    with record.open(encoding="utf-8", newline="") as file:
        rows = [
            _without_debug_information(root, row)
            for row in csv.reader(file)
            if row and _is_needed(PurePosixPath(row[0]))
        ]
    with record.open("w", encoding="utf-8", newline="") as file:
        csv.writer(file, lineterminator="\n").writerows(rows)
    return Distribution(root, information, [row[0] for row in rows])


def _without_debug_information(root: Path, row: list[str]) -> list[str]:
    file = root / row[0]
    content = file.read_bytes()
    smaller = without_debug_information(content)
    if smaller == content:
        return row
    file.write_bytes(smaller)
    digest = base64.urlsafe_b64encode(hashlib.sha256(smaller).digest()).rstrip(b"=").decode()
    return [row[0], f"sha256={digest}", str(len(smaller))]


def fits_later_versions(tag: str) -> bool:
    """Whether a wheel with a tag also runs on every version of Python after the one it is installed for."""
    pythons, abis, _ = tag.split("-")
    return "abi3" in abis.split(".") or (
        abis == "none" and any(python.startswith("py3") for python in pythons.split("."))
    )


def _is_needed(file: PurePosixPath) -> bool:
    if file.parts[0].endswith(".dist-info"):
        return file.name not in _ABOUT_THE_INSTALLATION
    return file.parts[0] != "bin" and "tests" not in file.parts[:-1] and file.suffix != ".pyi"
