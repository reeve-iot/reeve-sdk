import json
import re
import shutil
import tempfile
from importlib.metadata import version
from pathlib import Path

from .errors import BuildError
from .lock import uv
from .manifest import MANIFEST

RELEASES = "https://github.com/reeve-iot/reeve-sdk/releases/download"

_TEMPLATE = Path(__file__).parent / "template"
_PLUGIN_TYPE_ID = re.compile(r"[a-z][a-z0-9]*(-[a-z0-9]+)*")


def new(directory: Path, packages: str | None) -> None:
    """Makes a plugin in a new directory, whose name becomes its `pluginTypeId`.

    `packages` is the directory or address with the wheels of Reeve, by default the release of this version.
    """
    plugin_type_id = directory.name
    if _PLUGIN_TYPE_ID.fullmatch(plugin_type_id) is None:
        raise BuildError(
            f"'{plugin_type_id}' cannot be the pluginTypeId of a plugin, which is the name of its directory. "
            "Use lower-case letters, digits and single hyphens, with a letter first, such as acme-lamp."
        )
    if directory.exists() and (not directory.is_dir() or any(directory.iterdir())):
        raise BuildError(f"{directory} is not empty. Name a new directory.")
    release = version("reeve-plugin-dev")
    place = packages or f"{RELEASES}/v{release}"
    with tempfile.TemporaryDirectory(prefix="reeve-python-") as temporary:
        work = Path(temporary) / plugin_type_id
        shutil.copytree(_TEMPLATE, work)
        (work / "gitignore").rename(work / ".gitignore")
        _name(work, plugin_type_id)
        _choose_packages(work / "pyproject.toml", plugin_type_id, release, place)
        _choose_packing_tool(work / ".config", release)
        uv(
            work,
            "lock",
            "--quiet",
            refusal=f"The packages of the plugin cannot be locked. The wheels of reeve-plugin and reeve-plugin-dev "
            f"{release} have to be in {place}; name another place with --packages",
        )
        shutil.copytree(work, directory, dirs_exist_ok=True)
    print(f"made {directory}")


def _name(work: Path, plugin_type_id: str) -> None:
    words = [word.capitalize() for word in plugin_type_id.split("-")]
    path = work / MANIFEST
    manifest = json.loads(path.read_text(encoding="utf-8"))
    manifest["pluginTypeId"] = plugin_type_id
    manifest["displayName"] = manifest["declared"]["factory"]["displayName"] = " ".join(words)
    manifest["declared"]["parts"]["blocks"] = []
    path.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    for file in (work / "main.py", work / "tests/test_main.py"):
        text = file.read_text(encoding="utf-8")
        text = text.replace("from kelvin import KelvinBlock\n", "").replace("KelvinBlock, ", "")
        file.write_text(text.replace("LampPlugin", f"{''.join(words)}Plugin"), encoding="utf-8")


def _choose_packages(path: Path, plugin_type_id: str, release: str, packages: str) -> None:
    text = path.read_text(encoding="utf-8")
    text = text[: text.index("\n[tool.reeve]")]
    text = text.replace('name = "lamp"', f'name = "{plugin_type_id}"')
    text = text.replace('["reeve-plugin"]', f'["reeve-plugin=={release}"]')
    text = text.replace('"ruff"]', f'"reeve-plugin-dev=={release}", "ruff"]')
    kind, place = ("url", packages) if "://" in packages else ("path", str(Path(packages).resolve()))
    text += "\n[tool.uv.sources]\n" + "".join(
        f'{name} = {{ {kind} = "{place}/{name.replace("-", "_")}-{release}-py3-none-any.whl" }}\n'
        for name in ("reeve-plugin", "reeve-plugin-dev")
    )
    path.write_text(text, encoding="utf-8")


def _choose_packing_tool(directory: Path, release: str) -> None:
    directory.mkdir()
    tool = {"version": release, "commands": ["reeve-plugindev"], "rollForward": False}
    tools = {"version": 1, "isRoot": True, "tools": {"reeve.plugindev": tool}}
    (directory / "dotnet-tools.json").write_text(json.dumps(tools, indent=2) + "\n", encoding="utf-8")
