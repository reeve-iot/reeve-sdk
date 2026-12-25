import base64
import hashlib
import io
import tarfile
import zipfile
from itertools import product
from pathlib import Path

BACKEND = """
import pathlib, zipfile

def build_wheel(directory, config_settings=None, metadata_directory=None):
    name = "{name}-1.0-{tag}.whl"
    with zipfile.ZipFile(pathlib.Path(directory, name), "w") as wheel:
        wheel.writestr("{name}/__init__.py", "")
        wheel.writestr("{name}-1.0.dist-info/METADATA", "Metadata-Version: 2.1\\nName: {name}\\nVersion: 1.0\\n")
        wheel.writestr("{name}-1.0.dist-info/WHEEL", "Wheel-Version: 1.0\\nRoot-Is-Purelib: true\\nTag: {tag}\\n")
        files = [f"{{file}},," for file in wheel.namelist()] + ["{name}-1.0.dist-info/RECORD,,"]
        wheel.writestr("{name}-1.0.dist-info/RECORD", "\\n".join(files))
    return name
"""


def add_wheel(
    index: Path,
    name: str,
    tag: str,
    files: dict[str, str | bytes] | None = None,
    metadata: str = "License-Expression: MIT\n",
    programs: str | None = None,
    version: str = "1.0",
) -> None:
    """Adds a wheel to an index in a directory."""
    information = f"{name}-{version}.dist-info"
    content: dict[str, str | bytes] = {
        **(files if files is not None else {f"{name}/__init__.py": ""}),
        f"{information}/METADATA": f"Metadata-Version: 2.4\nName: {name}\nVersion: {version}\n{metadata}",
        f"{information}/WHEEL": "Wheel-Version: 1.0\nRoot-Is-Purelib: true\n"
        + "".join(f"Tag: {each}\n" for each in _expanded(tag)),
        **({f"{information}/entry_points.txt": programs} if programs else {}),
    }
    record = "".join(f"{file},sha256={_hash(value)},{len(_bytes(value))}\n" for file, value in content.items())
    path = index / name.replace("_", "-") / f"{name}-{version}-{tag}.whl"
    path.parent.mkdir(exist_ok=True)
    with zipfile.ZipFile(path, "w") as wheel:
        for file, value in {**content, f"{information}/RECORD": f"{record}{information}/RECORD,,\n"}.items():
            wheel.writestr(file, value)
    write_page(path.parent)


def add_source(index: Path, name: str, built_tag: str) -> None:
    """Adds a source package to an index that builds, without any tool, a wheel with the given tag."""
    path = index / name / f"{name}-1.0.tar.gz"
    path.parent.mkdir(exist_ok=True)
    content = {
        "PKG-INFO": f"Metadata-Version: 2.4\nName: {name}\nVersion: 1.0\n",
        "pyproject.toml": f'[project]\nname = "{name}"\nversion = "1.0"\n'
        '[build-system]\nrequires = []\nbuild-backend = "backend"\nbackend-path = ["."]\n',
        "backend.py": BACKEND.format(name=name, tag=built_tag),
    }
    with tarfile.open(path, "w:gz") as archive:
        for file, text in content.items():
            entry = tarfile.TarInfo(f"{name}-1.0/{file}")
            entry.size = len(text.encode())
            archive.addfile(entry, io.BytesIO(text.encode()))
    write_page(path.parent)


def write_page(directory: Path) -> None:
    """Writes the page of a package, which states the hash of each of its files."""
    files = sorted(file for file in directory.iterdir() if file.name != "index.html")
    links = (
        f'<a href="{file.name}#sha256={hashlib.sha256(file.read_bytes()).hexdigest()}">{file.name}</a>'
        for file in files
    )
    (directory / "index.html").write_text("\n".join(links))


def _expanded(tag: str) -> list[str]:
    return ["-".join(parts) for parts in product(*(part.split(".") for part in tag.split("-")))]


def _bytes(value: str | bytes) -> bytes:
    return value.encode() if isinstance(value, str) else value


def _hash(value: str | bytes) -> str:
    return base64.urlsafe_b64encode(hashlib.sha256(_bytes(value)).digest()).rstrip(b"=").decode()
