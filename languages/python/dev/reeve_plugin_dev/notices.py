import json
from collections.abc import Iterable
from pathlib import Path
from typing import Any

from .distributions import Distribution
from .lock import Lock

NOTICES = "THIRD-PARTY-NOTICES.txt"

_LICENCE_FILES = ("LICENSE*", "LICENCE*", "COPYING*", "NOTICE*", "AUTHORS*", "licenses/**/*")
_INTRODUCTION = (
    "This plugin contains the packages below, each under its own licence.\n"
    "Their tests, type stubs, command line programs and debug information are left out. Nothing else is changed.\n"
)


def write_notices(directory: Path, distributions: Iterable[Distribution], lock: Lock) -> None:
    """Writes the licences of the packages of a build, from the packages' own metadata and the texts of the plugin."""
    by_name = {
        distribution.information.name.lower(): distribution for distribution in sorted(distributions, key=_is_compiled)
    }
    sections = [_INTRODUCTION, *(_section(by_name[name], lock) for name in sorted(by_name))]
    (directory / NOTICES).write_text(f"\n{'=' * 80}\n\n".join(sections), encoding="utf-8")


def _section(distribution: Distribution, lock: Lock) -> str:
    lines = [f"{distribution.name} {distribution.version}", f"Licence: {_licence(distribution)}"]
    if source := lock.source_of(distribution):
        lines.append(f"Source: {source}")
    notice = lock.notice_of(distribution)
    parts = _parts(distribution)
    if parts:
        lines += ["Contains, as the package states:", *(f"  {part}" for part in parts)]
    elif notice is None and _is_compiled(distribution):
        lines.append("It has compiled modules, and the package does not list the code in them.")
    texts = [
        file.read_text(encoding="utf-8", errors="replace").strip()
        for pattern in _LICENCE_FILES
        for file in sorted(distribution.information.glob(pattern))
        if file.is_file()
    ]
    if notice:
        texts.append(notice)
    return "\n".join(lines) + "\n\n" + ("\n\n".join(texts) or "The package brings no licence text.") + "\n"


def _is_compiled(distribution: Distribution) -> bool:
    return any(".so" in Path(file).suffixes for file in distribution.files)


def _parts(distribution: Distribution) -> list[str]:
    parts: set[str] = set()
    unread: list[str] = []
    for file in sorted(distribution.information.glob("sboms/**/*")):
        if not file.is_file():
            continue
        if (components := _components(file)) is None:
            unread.append(file.name)
        else:
            parts.update(_part(component) for component in components if component.get("scope") != "excluded")
    return [*sorted(parts), *([f"and what its files {', '.join(unread)} list"] if unread else [])]


def _components(file: Path) -> list[dict[str, Any]] | None:
    try:
        content: Any = json.loads(file.read_bytes())
    except ValueError:
        return None
    return content.get("components", []) if content.get("bomFormat") == "CycloneDX" else None


def _part(component: dict[str, Any]) -> str:
    licences = [
        entry.get("expression") or entry["license"].get("id") or entry["license"]["name"]
        for entry in component.get("licenses", [])
    ]
    name = f"{component['name']} {component.get('version', '')}".strip()
    return f"{name}: {', '.join(licences) or 'licence not stated'}"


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
