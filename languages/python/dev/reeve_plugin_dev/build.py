import shutil
import tempfile
from collections.abc import Iterable
from pathlib import Path

from .distributions import Distribution, fits_later_versions
from .errors import BuildError
from .lock import PLATFORMS, Lock
from .manifest import PythonRequirement, read_requirement
from .notices import write_notices

LAUNCHERS = Path(__file__).parent / "launcher"
LAUNCHER = "python-plugin"
LAYER_LIMIT = 50 * 1024 * 1024

_MAIN = "main.py"
_PACKAGES = "packages"
_TAR_BLOCK = 512
_NOT_IN_A_BUILD = {"conftest.py", "tests"}


def build(project: Path, out: Path) -> None:
    """Builds a plugin for every platform, each into its directory below `out`."""
    requirement = read_requirement(project)
    if not (project / _MAIN).is_file():
        raise BuildError(f"There is no {_MAIN} in {project}. It is the file a plugin starts with.")
    for platform in PLATFORMS:
        _refuse_foreign(out / platform)
    lock = Lock(project, requirement.later_versions_fit)
    with tempfile.TemporaryDirectory(prefix="reeve-python-") as temporary:
        work = Path(temporary)
        packages = [
            package for platform in PLATFORMS for package in _build_platform(project, platform, requirement, lock, work)
        ]
        _refuse_large(work, packages)
        out.mkdir(parents=True, exist_ok=True)
        for platform in PLATFORMS:
            target = out / platform
            if target.exists():
                shutil.rmtree(target)
            shutil.move(work / platform, target)
            print(f"built {target}")


def _build_platform(
    project: Path, platform: str, requirement: PythonRequirement, lock: Lock, work: Path
) -> list[Distribution]:
    target = work / platform
    target.mkdir()
    launcher = LAUNCHERS / platform / LAUNCHER
    if not launcher.is_file():
        raise BuildError(f"This installation of reeve-plugin-dev has no launcher for {platform}: {launcher}")
    shutil.copy(launcher, target)
    (target / LAUNCHER).chmod(0o755)
    _copy_plugin(project, target)

    installed = {
        version: lock.install(platform, version, work / "installed" / platform / version)
        for version in requirement.versions
    }
    _sort(installed, target)
    packages = [package for each in installed.values() for package in each.values()]
    write_notices(target, packages, lock)
    return packages


def _copy_plugin(project: Path, target: Path) -> None:
    for source in project.iterdir():
        if source.name in _NOT_IN_A_BUILD:
            continue
        if source.suffix == ".py":
            shutil.copy(source, target)
        elif (source / "__init__.py").is_file():
            shutil.copytree(source, target / source.name, ignore=shutil.ignore_patterns("__pycache__"))


def _sort(installed: dict[str, dict[str, Distribution]], target: Path) -> None:
    first, *others = installed.values()
    common = {
        name
        for name, package in first.items()
        if all(name in other for other in others) and all(fits_later_versions(tag) for tag in package.tags)
    }
    for name in common:
        first[name].copy_to(target / _PACKAGES)
    if all(packages.keys() == common for packages in installed.values()):
        return
    for version, packages in installed.items():
        directory = target / f"{_PACKAGES}-cp{version.replace('.', '')}"
        directory.mkdir()
        for name in packages.keys() - common:
            packages[name].copy_to(directory)
        if not any(directory.iterdir()):
            (directory / ".keep").touch()


def _refuse_foreign(directory: Path) -> None:
    if directory.exists() and not (directory / LAUNCHER).is_file():
        raise BuildError(f"{directory} exists and is not a build of a plugin. Remove it or choose another --out.")


def _refuse_large(work: Path, packages: Iterable[Distribution]) -> None:
    size = sum(
        _TAR_BLOCK + -(-file.stat().st_size // _TAR_BLOCK) * _TAR_BLOCK
        for platform in PLATFORMS
        for file in (work / platform).rglob("*")
        if file.is_file()
    )
    if size < LAYER_LIMIT:
        return
    sizes = {package.name: package.size for package in packages}
    largest = sorted(sizes, key=lambda name: sizes[name], reverse=True)[:3]
    raise BuildError(
        f"The builds of all platforms have {_mebibytes(size)} together, and Reeve takes less than "
        f"{_mebibytes(LAYER_LIMIT)}. The largest packages, on one platform: "
        + ", ".join(f"{name} ({_mebibytes(sizes[name])})" for name in largest)
    )


def _mebibytes(size: int) -> str:
    return f"{size / 1024 / 1024:.1f} MiB"
