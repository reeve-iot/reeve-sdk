from collections.abc import Iterable
from pathlib import Path

from .distributions import Distribution
from .lock import Lock

NOTICES = "THIRD-PARTY-NOTICES.txt"

_LICENCE_FILES = ("LICENSE*", "LICENCE*", "COPYING*", "NOTICE*", "AUTHORS*", "licenses/**/*")
_INTRODUCTION = (
    "This plugin contains the packages below, each under its own licence.\n"
    "Their tests, type stubs, command line programs and debug information are left out. Nothing else is changed.\n"
)


def write_notices(directory: Path, distributions: Iterable[Distribution], lock: Lock) -> None:
    """Writes the licences of the packages of a build, from the packages' own metadata."""
    by_name = {distribution.information.name.lower(): distribution for distribution in distributions}
    sections = [_INTRODUCTION, *(_section(by_name[name], lock) for name in sorted(by_name))]
    (directory / NOTICES).write_text(f"\n{'=' * 80}\n\n".join(sections), encoding="utf-8")


def _section(distribution: Distribution, lock: Lock) -> str:
    lines = [f"{distribution.name} {distribution.version}", f"Licence: {_licence(distribution)}"]
    if source := lock.source_of(distribution):
        lines.append(f"Source: {source}")
    texts = [
        file.read_text(encoding="utf-8", errors="replace").strip()
        for pattern in _LICENCE_FILES
        for file in sorted(distribution.information.glob(pattern))
        if file.is_file()
    ]
    return "\n".join(lines) + "\n\n" + ("\n\n".join(texts) or "The package brings no licence text.") + "\n"


def _licence(distribution: Distribution) -> str:
    metadata = distribution.metadata
    classifiers = [
        value.rsplit(" :: ", 1)[1] for value in metadata.get_all("Classifier", []) if value.startswith("License :: ")
    ]
    stated: str = metadata["License"] or ""
    return (
        metadata["License-Expression"]
        or (stated if "\n" not in stated else "")
        or ", ".join(classifiers)
        or "not stated in the metadata of the package"
    )
