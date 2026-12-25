import json
import re
import subprocess
import sys
import tomllib
from datetime import datetime
from pathlib import Path
from typing import Any, cast
from urllib.parse import urlsplit

from packaging.specifiers import SpecifierSet
from packaging.utils import canonicalize_name
from packaging.version import Version

from .distributions import Distribution, fits_later_versions, read_distributions
from .errors import BuildError
from .manifest import LAST_MINOR

PLATFORMS = {"linux-x64": "x86_64-manylinux_2_40", "linux-arm64": "aarch64-manylinux_2_40"}

_LOCK = "uv.lock"
_FILE_KINDS = ("archive", "directory", "sdist", "vcs")
_NO_WHEEL = re.compile(r"Package `([^`]+)` can't be installed because it is marked as `--no-build`")
_BUILT_FOR_ANOTHER = re.compile(r"The built wheel `([^-`]+)-[^`]*` is not compatible")


class Lock:
    """The packages of a plugin's `uv.lock`, which `uv` installs for a platform and a version of Python."""

    def __init__(self, project: Path, later_versions_fit: bool) -> None:
        self._project = project
        self._later_versions_fit = later_versions_fit
        if not (project / _LOCK).is_file():
            raise BuildError(f"There is no {_LOCK} in {project}. Run uv lock in the directory of the plugin.")
        exported = uv(
            project,
            "export",
            "--quiet",
            "--locked",
            "--no-default-groups",
            "--no-emit-project",
            "--format=pylock.toml",
            refusal="The packages of the plugin cannot be read from its uv.lock",
        )
        self._content: dict[str, Any] = tomllib.loads(exported)
        self._packages: list[dict[str, Any]] = self._content.get("packages", [])
        self._names = {canonicalize_name(package["name"]) for package in self._packages}
        self._refuse_unhashed()
        settings: dict[str, Any] = _read_toml(project / "pyproject.toml").get("tool", {}).get("reeve", {})
        self._built_from_source = {canonicalize_name(name) for name in settings.get("build-from-source", [])}
        self._notices = {canonicalize_name(name): project / file for name, file in settings.get("notices", {}).items()}
        self._refuse_lost_notices()
        for package in self._packages:
            self._prepare(package)

    def install(self, platform: str, version: str, directory: Path) -> dict[str, Distribution]:
        """Installs the packages for a platform and a version of Python into a new directory."""
        self._refuse_unlocked(version)
        directory.mkdir(parents=True)
        file = directory.with_name(f"pylock.{version.replace('.', '-')}.toml")
        file.write_text("\n".join(f"{key} = {_toml(value)}" for key, value in self._content.items()), encoding="utf-8")
        sources = [
            f"--no-binary={name}" if name in self._built_from_source else f"--only-binary={name}"
            for name in sorted(self._names)
        ]
        try:
            uv(
                self._project,
                "pip",
                "install",
                "--quiet",
                "--preview-features=pylock",
                "--no-deps",
                "--link-mode=copy",
                f"--python={sys.executable}",
                f"--python-platform={PLATFORMS[platform]}",
                f"--python-version={version}",
                f"--target={directory}",
                f"--requirements={file}",
                *sources,
                refusal=f"The packages for {platform} and Python {version} cannot be installed",
            )
        except _UvError as error:
            raise self._explained(error, platform, version) from error
        installed = read_distributions(directory)
        for package in installed.values():
            is_built = canonicalize_name(package.name) in self._built_from_source
            if is_built and not all(tag.endswith("-none-any") for tag in package.tags):
                raise _not_pure(package.name)
        return installed

    def source_of(self, distribution: Distribution) -> str | None:
        """The public address a package comes from, its source if there is one, without a user and a password."""
        for package in self._named(distribution.name):
            if Version(package.get("version", distribution.version)) != Version(distribution.version):
                continue
            for place in [*_places(package), *package.get("wheels", [])]:
                url: str = place.get("url", "")
                address = urlsplit(url)
                if address.scheme == "https":
                    public = address._replace(netloc=address.netloc.rpartition("@")[2]).geturl()
                    return f"{public}@{place['commit-id']}" if "commit-id" in place else public
        return None

    def notice_of(self, distribution: Distribution) -> str | None:
        """The text the plugin adds to the licences a package brings."""
        file = self._notices.get(canonicalize_name(distribution.name))
        return None if file is None else file.read_text(encoding="utf-8").strip()

    def _named(self, name: str) -> list[dict[str, Any]]:
        return [package for package in self._packages if canonicalize_name(package["name"]) == canonicalize_name(name)]

    def _refuse_unhashed(self) -> None:
        for package in _read_toml(self._project / _LOCK).get("package", []):
            files: list[dict[str, Any]] = [
                *package.get("wheels", []),
                *([package["sdist"]] if "sdist" in package else []),
            ]
            if canonicalize_name(package["name"]) in self._names and not all("hash" in file for file in files):
                raise BuildError(
                    f"{_LOCK} has no hash for the package {package['name']}, so a changed file would go unnoticed. "
                    "Take the package from an index that states hashes, or name its file by path or URL."
                )

    def _refuse_lost_notices(self) -> None:
        for name, file in self._notices.items():
            if name not in self._names:
                raise BuildError(
                    f"[tool.reeve.notices] in pyproject.toml has a text for {name}, but the plugin does not need the "
                    f"package {name}. Correct the name or take the entry out."
                )
            if not file.is_file():
                raise BuildError(f"There is no {file}, which [tool.reeve.notices] in pyproject.toml names for {name}.")

    def _prepare(self, package: dict[str, Any]) -> None:
        for place in [*_places(package), *package.get("wheels", [])]:
            if "path" in place:
                place["path"] = str((self._project / place["path"]).resolve())
        if "directory" in package:
            package["directory"]["editable"] = False
        if self._later_versions_fit:
            if "wheels" in package:
                package["wheels"] = [wheel for wheel in package["wheels"] if _is_for_later_versions(wheel)]
            if "archive" in package and not _is_for_later_versions(package["archive"]):
                del package["archive"]
                package["wheels"] = []

    def _refuse_unlocked(self, version: str) -> None:
        locked: str = self._content.get("requires-python", "")
        if not SpecifierSet(locked).contains(f"{version}.99"):
            raise BuildError(
                f"The manifest names Python {version}, but uv.lock holds packages for {locked} only. "
                "Change requires-python in pyproject.toml, or the manifest, and run uv lock."
            )
        if self._later_versions_fit and (left_out := _first_left_out(locked, version)) is not None:
            raise BuildError(
                f"The manifest has python.minimum, so the plugin runs on every version from {version} on, but "
                f"requires-python in pyproject.toml, {locked}, leaves out Python {left_out}. "
                "Take the limit out and run uv lock, or list the versions in python.versions."
            )

    def _explained(self, error: "_UvError", platform: str, version: str) -> BuildError:
        text = " ".join(error.text.split())
        if match := _BUILT_FOR_ANOTHER.search(text):
            return _not_pure(match[1])
        if (match := _NO_WHEEL.search(text)) is None:
            return error
        name = match[1]
        packages = self._named(name)
        if not any("wheels" in package for package in packages):
            return BuildError(
                f"The package {name} has no wheel, only its source. If it is pure Python, name it in pyproject.toml: "
                f'[tool.reeve] build-from-source = ["{name}"].'
            )
        if self._later_versions_fit and not any(package.get("wheels") for package in packages):
            return BuildError(
                f"The package {name} is built for each version of Python, but the manifest has python.minimum, "
                "which needs packages that fit every later version. List the versions in python.versions."
            )
        return BuildError(
            f"The package {name} has no wheel for {platform} and Python {version}. "
            "Use a version of the package that has one, or take that version of Python out of the manifest."
        )


class _UvError(BuildError):
    def __init__(self, refusal: str, text: str) -> None:
        super().__init__(f"{refusal}. uv says:\n{text}")
        self.text = text


def uv(project: Path, *arguments: str, refusal: str) -> str:
    """Runs `uv` in the directory of a plugin and returns what it prints."""
    try:
        result = subprocess.run(["uv", *arguments], cwd=project, capture_output=True, text=True, check=False)
    except FileNotFoundError as error:
        raise BuildError("uv is not installed: https://docs.astral.sh/uv/getting-started/installation/") from error
    if result.returncode != 0:
        raise _UvError(refusal, result.stderr.strip())
    return result.stdout


def _read_toml(path: Path) -> dict[str, Any]:
    return tomllib.loads(path.read_text(encoding="utf-8"))


def _first_left_out(specifiers: str, minimum: str) -> str | None:
    allowed = SpecifierSet(specifiers)
    later = (f"3.{minor}" for minor in range(int(minimum.removeprefix("3.")), LAST_MINOR + 1))
    return next((version for version in later if not allowed.contains(f"{version}.99")), None)


def _places(package: dict[str, Any]) -> list[dict[str, Any]]:
    return [package[kind] for kind in _FILE_KINDS if kind in package]


def _not_pure(name: str) -> BuildError:
    return BuildError(
        f"The package {name} is not pure Python, so it cannot be built from its source for every platform. "
        "Use a version of it that has wheels, and take it out of build-from-source."
    )


def _is_for_later_versions(file: dict[str, Any]) -> bool:
    name: str = file.get("name") or file.get("path") or file["url"]
    return not name.endswith(".whl") or fits_later_versions("-".join(name.removesuffix(".whl").rsplit("-", 3)[1:]))


def _toml(value: object) -> str:
    if isinstance(value, dict):
        table = cast(dict[str, object], value)
        return "{" + ", ".join(f"{json.dumps(key)} = {_toml(item)}" for key, item in table.items()) + "}"
    if isinstance(value, list):
        return "[" + ", ".join(_toml(item) for item in cast(list[object], value)) + "]"
    return value.isoformat() if isinstance(value, datetime) else json.dumps(value, ensure_ascii=False)
