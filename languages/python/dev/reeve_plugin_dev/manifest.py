import json
import re
from dataclasses import dataclass
from pathlib import Path
from typing import Any

from .errors import BuildError

MANIFEST = "reeve-plugin.json"
LAST_MINOR = 999

_MAX_VERSIONS = 8


@dataclass(frozen=True)
class PythonRequirement:
    """The member `python` of a manifest: the versions to install packages for, and whether later ones fit too."""

    versions: list[str]
    later_versions_fit: bool


def read_requirement(project: Path) -> PythonRequirement:
    """Reads which Python the plugin needs from its manifest."""
    path = project / MANIFEST
    if not path.is_file():
        raise BuildError(f"There is no {MANIFEST} in {project}. Run the command in the directory of the plugin.")
    try:
        manifest: Any = json.loads(path.read_text(encoding="utf-8"))
    except ValueError as error:
        raise BuildError(f"{path} is not JSON: {error}") from error
    match manifest:
        case {"python": {"versions": [_, *_] as versions}} if "minimum" not in manifest["python"]:
            requirement = PythonRequirement([*versions], later_versions_fit=False)
        case {"python": {"minimum": minimum}} if "versions" not in manifest["python"]:
            requirement = PythonRequirement([minimum], later_versions_fit=True)
        case _:
            requirement = None
    if requirement is None or not all(_is_version(version) for version in requirement.versions):
        raise BuildError(
            f"{path} does not say which Python the plugin needs. "
            'Add "python": { "minimum": "3.13" }, or "python": { "versions": ["3.14", "3.15"] } '
            "when it needs packages built for one version of Python."
        )
    minors = [int(version.removeprefix("3.")) for version in requirement.versions]
    if minors != sorted(set(minors)) or len(minors) > _MAX_VERSIONS:
        raise BuildError(
            f"{path} has {', '.join(requirement.versions)} in python.versions. "
            f"List one to {_MAX_VERSIONS} versions in ascending order, each once."
        )
    return requirement


def _is_version(value: object) -> bool:
    return isinstance(value, str) and re.fullmatch(r"3\.(0|[1-9]\d{0,2})", value, re.ASCII) is not None
