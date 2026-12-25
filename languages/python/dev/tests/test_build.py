import os
import sys
import tarfile
from pathlib import Path

import pytest
from conftest import PluginProject
from index import add_source, add_wheel

from reeve_plugin_dev import build

X64 = "manylinux_2_17_x86_64"
ARM64 = "manylinux_2_28_aarch64"
MINIMUM: dict[str, object] = {"minimum": "3.13"}
VERSIONS: dict[str, object] = {"versions": ["3.14", "3.15"]}


def add_compiled(index: Path, name: str, *tags: str) -> None:
    for tag in tags:
        add_wheel(index, name, tag, {f"{name}/__init__.py": "", f"{name}/speed.so": f"built for {tag}"})


def test_a_plugin_for_every_later_version_gets_pure_and_stable_packages(plugin: PluginProject) -> None:
    add_wheel(plugin.index, "pure", "py3-none-any")
    add_compiled(plugin.index, "stable", *(f"cp3{n}-abi3-{p}" for n in (9, 13, 15) for p in (X64, ARM64)))
    add_compiled(plugin.index, "either", *(f"cp313-cp313-{p}" for p in (X64, ARM64)), "py3-none-any")
    plugin.write(MINIMUM, "pure", "stable", "either")
    plugin.lock()

    plugin.build()

    for platform, tag in (("linux-x64", X64), ("linux-arm64", ARM64)):
        build_directory = plugin.out / platform
        assert (build_directory / "python-plugin").read_text() == f"launcher for {platform}"
        assert os.access(build_directory / "python-plugin", os.X_OK)
        assert (build_directory / "packages/stable/speed.so").read_text() == f"built for cp313-abi3-{tag}"
        assert (build_directory / "packages/either/speed.so").read_text() == "built for py3-none-any"
        assert (build_directory / "packages/pure/__init__.py").is_file()
        assert {path.name for path in build_directory.iterdir()} == {
            "main.py",
            "packages",
            "python-plugin",
            "THIRD-PARTY-NOTICES.txt",
        }


def test_a_package_built_per_version_lies_whole_beside_its_version(plugin: PluginProject) -> None:
    add_wheel(plugin.index, "pure", "py3-none-any")
    add_compiled(plugin.index, "stable", *(f"{t}-{p}" for t in ("cp39-abi3", "cp315-abi3.abi3t") for p in (X64, ARM64)))
    add_compiled(plugin.index, "fast", *(f"cp3{n}-cp3{n}-{p}" for n in (14, 15) for p in (X64, ARM64)))
    plugin.write(VERSIONS, "pure", "stable", "fast")
    plugin.lock()

    plugin.build()

    for platform, tag in (("linux-x64", X64), ("linux-arm64", ARM64)):
        build_directory = plugin.out / platform
        for n in (14, 15):
            own = build_directory / f"packages-cp3{n}"
            assert (own / "fast/speed.so").read_text() == f"built for cp3{n}-cp3{n}-{tag}"
            assert {path.name for path in own.iterdir()} == {"fast", "fast-1.0.dist-info"}
        assert (build_directory / "packages/stable/speed.so").read_text() == f"built for cp39-abi3-{tag}"
        assert {path.name for path in (build_directory / "packages").iterdir()} == {
            "pure",
            "pure-1.0.dist-info",
            "stable",
            "stable-1.0.dist-info",
        }


def test_every_listed_version_has_its_directory_when_one_needs_it(plugin: PluginProject) -> None:
    add_wheel(plugin.index, "pure", "py3-none-any")
    add_wheel(plugin.index, "backport", "py3-none-any")
    plugin.write(VERSIONS, "pure", "backport; python_version < '3.15'")
    plugin.lock()

    plugin.build()

    files = plugin.files("linux-x64")
    assert "packages-cp314/backport/__init__.py" in files
    assert "packages-cp315/.keep" in files
    assert "packages/pure/__init__.py" in files


@pytest.mark.parametrize("python", [MINIMUM, VERSIONS])
def test_pure_packages_need_no_directory_per_version(plugin: PluginProject, python: dict[str, object]) -> None:
    add_wheel(plugin.index, "pure", "py3-none-any")
    add_wheel(plugin.index, "older", "py2.py3-none-any")
    plugin.write(python, "pure", "older")
    plugin.lock()

    plugin.build()

    assert not [file for file in plugin.files("linux-x64") if file.startswith("packages-")]


def test_the_plugin_comes_with_its_modules_and_without_its_tests(plugin: PluginProject) -> None:
    for file in ("lamp.py", "conftest.py", "parts/__init__.py", "parts/data.json", "tests/__init__.py", "notes/a.txt"):
        (plugin.root / file).parent.mkdir(exist_ok=True)
        (plugin.root / file).write_text("")
    plugin.write(MINIMUM)
    plugin.lock()

    plugin.build()

    assert plugin.files("linux-x64") == {
        "main.py",
        "lamp.py",
        "parts/__init__.py",
        "parts/data.json",
        "python-plugin",
        "THIRD-PARTY-NOTICES.txt",
    }


def test_a_package_comes_without_programs_tests_stubs_and_traces_of_the_computer(plugin: PluginProject) -> None:
    add_wheel(
        plugin.index,
        "pure",
        "py3-none-any",
        {"pure/__init__.py": "", "pure/py.typed": "", "pure/a.pyi": "", "pure/tests/__init__.py": "", "tests/b.py": ""},
        programs="[console_scripts]\npure = pure:main\n",
    )
    plugin.write(MINIMUM, "pure")
    plugin.lock()

    plugin.build()

    packages = {file.removeprefix("packages/") for file in plugin.files("linux-x64") if file.startswith("packages/")}
    assert packages == {
        "pure/__init__.py",
        "pure/py.typed",
        "pure-1.0.dist-info/METADATA",
        "pure-1.0.dist-info/RECORD",
        "pure-1.0.dist-info/WHEEL",
        "pure-1.0.dist-info/entry_points.txt",
    }
    record = (plugin.out / "linux-x64/packages/pure-1.0.dist-info/RECORD").read_text()
    assert {line.split(",")[0] for line in record.splitlines()} == packages


def test_a_named_package_is_built_from_its_source(plugin: PluginProject) -> None:
    add_source(plugin.index, "sourced", "py3-none-any")
    plugin.write(MINIMUM, "sourced", more='[tool.reeve]\nbuild-from-source = ["Sourced"]\n')
    plugin.lock()

    plugin.build()

    assert "packages/sourced/__init__.py" in plugin.files("linux-arm64")


def test_a_named_package_is_built_from_its_source_although_it_has_wheels(plugin: PluginProject) -> None:
    add_compiled(plugin.index, "sourced", f"cp314-cp314-{X64}", f"cp314-cp314-{ARM64}")
    add_source(plugin.index, "sourced", "py3-none-any")
    plugin.write({"versions": ["3.14"]}, "sourced", more='[tool.reeve]\nbuild-from-source = ["sourced"]\n')
    plugin.lock()

    plugin.build()

    assert "packages/sourced/__init__.py" in plugin.files("linux-x64")


def test_a_package_that_is_edited_in_its_directory_goes_into_the_build_whole(plugin: PluginProject) -> None:
    add_source(plugin.index, "sourced", "py3-none-any")
    with tarfile.open(plugin.index / "sourced/sourced-1.0.tar.gz") as archive:
        archive.extractall(plugin.root.parent, filter="data")
    more = '[tool.reeve]\nbuild-from-source = ["sourced"]\n'
    more += '[tool.uv.sources]\nsourced = { path = "../sourced-1.0", editable = true }\n'
    plugin.write(MINIMUM, "sourced", more=more)
    plugin.lock()

    plugin.build()

    assert "packages/sourced/__init__.py" in plugin.files("linux-x64")


def test_a_package_locked_in_two_versions_is_taken_in_the_one_for_the_python(plugin: PluginProject) -> None:
    for version in ("1.0", "2.0"):
        for tag in (f"cp313-cp313-{X64}", f"cp313-cp313-{ARM64}", "py3-none-any"):
            add_wheel(plugin.index, "either", tag, {"either/__init__.py": f"{version} {tag}"}, version=version)
    plugin.write(MINIMUM, "either==1.0; python_version < '3.14'", "either==2.0; python_version >= '3.14'")
    plugin.lock()

    plugin.build()

    assert (plugin.out / "linux-x64/packages/either/__init__.py").read_text() == "1.0 py3-none-any"


def test_a_second_build_replaces_the_first(plugin: PluginProject) -> None:
    (plugin.root / "old.py").write_text("")
    plugin.write(MINIMUM)
    plugin.lock()
    plugin.build()
    (plugin.root / "old.py").unlink()

    plugin.build()

    assert "old.py" not in plugin.files("linux-x64")


def test_a_directory_that_is_no_build_is_left_alone(plugin: PluginProject) -> None:
    plugin.write(MINIMUM)
    plugin.lock()
    precious = plugin.out / "linux-arm64/precious.txt"
    precious.parent.mkdir(parents=True)
    precious.write_text("")

    assert "is not a build of a plugin" in plugin.refusal()
    assert precious.exists()


def test_development_packages_are_left_out(plugin: PluginProject) -> None:
    add_wheel(plugin.index, "checker", "py3-none-any")
    plugin.write(MINIMUM, more='[dependency-groups]\ndev = ["checker"]\n')
    plugin.lock()

    plugin.build()

    assert not [file for file in plugin.files("linux-x64") if "checker" in file]


def test_no_lock_is_refused(plugin: PluginProject) -> None:
    plugin.write(MINIMUM)

    refusal = plugin.refusal()

    assert "There is no uv.lock" in refusal


def test_an_outdated_lock_is_refused(plugin: PluginProject) -> None:
    add_wheel(plugin.index, "pure", "py3-none-any")
    plugin.write(MINIMUM)
    plugin.lock()
    plugin.write(MINIMUM, "pure")

    assert "uv.lock" in plugin.refusal()


def test_a_file_with_another_hash_than_the_lock_is_refused(plugin: PluginProject) -> None:
    add_wheel(plugin.index, "pure", "py3-none-any")
    plugin.write(MINIMUM, "pure")
    plugin.lock()
    add_wheel(plugin.index, "pure", "py3-none-any", {"pure/__init__.py": "import os"})

    refusal = plugin.refusal()

    assert "pure" in refusal
    assert "Hash mismatch" in refusal


def test_a_lock_without_hashes_is_refused(plugin: PluginProject) -> None:
    add_wheel(plugin.index, "pure", "py3-none-any")
    plugin.write(MINIMUM, "pure")
    settings = plugin.root / "pyproject.toml"
    settings.write_text(
        settings.read_text()
        .replace(plugin.index.as_uri(), "../wheels/pure")
        .replace("default", 'format = "flat", default')
    )
    plugin.lock()

    assert "uv.lock has no hash for the package pure" in plugin.refusal()


def test_a_package_with_only_its_source_is_refused(plugin: PluginProject) -> None:
    add_source(plugin.index, "sourced", "py3-none-any")
    plugin.write(MINIMUM, "sourced")
    plugin.lock()

    assert 'build-from-source = ["sourced"]' in plugin.refusal()


@pytest.mark.parametrize("tag", ["cp313-cp313-linux_x86_64", "cp312-cp312-linux_x86_64", "py3-none-linux_x86_64"])
def test_a_named_package_that_is_not_pure_is_refused(plugin: PluginProject, tag: str) -> None:
    add_source(plugin.index, "sourced", tag)
    plugin.write(MINIMUM, "sourced", more='[tool.reeve]\nbuild-from-source = ["sourced"]\n')
    plugin.lock()

    assert "sourced is not pure Python" in plugin.refusal()


def test_a_package_built_per_version_is_refused_beside_a_minimum(plugin: PluginProject) -> None:
    add_compiled(plugin.index, "fast", *(f"cp3{n}-cp3{n}-{p}" for n in (13, 14) for p in (X64, ARM64)))
    plugin.write(MINIMUM, "fast")
    plugin.lock()

    refusal = plugin.refusal()

    assert "fast is built for each version" in refusal
    assert "python.versions" in refusal


@pytest.mark.parametrize(
    ("tags", "missing"),
    [
        ([f"cp314-cp314-{X64}", f"cp314-cp314-{ARM64}", f"cp315-cp315-{X64}"], "linux-arm64 and Python 3.15"),
        ([f"cp314-cp314-{X64}", f"cp314-cp314-{ARM64}"], "linux-x64 and Python 3.15"),
        ([f"cp39-abi3-{X64}"], "linux-arm64 and Python 3.14"),
        (["cp39-abi3-musllinux_1_2_x86_64", "cp39-abi3-musllinux_1_2_aarch64"], "linux-x64 and Python 3.14"),
    ],
)
def test_a_package_without_a_wheel_for_a_target_is_refused(
    plugin: PluginProject, tags: list[str], missing: str
) -> None:
    add_compiled(plugin.index, "fast", *tags)
    plugin.write(VERSIONS, "fast")
    plugin.lock()

    assert f"fast has no wheel for {missing}" in plugin.refusal()


def test_a_file_built_for_one_version_is_refused_beside_a_minimum(plugin: PluginProject) -> None:
    add_wheel(plugin.index, "fast", "cp314-cp314-manylinux_2_17_x86_64")
    [wheel] = (plugin.index / "fast").glob("*.whl")
    plugin.write(MINIMUM, "fast", more=f'[tool.uv.sources]\nfast = {{ path = "{wheel}" }}\n')
    plugin.lock()

    assert "fast is built for each version of Python" in plugin.refusal()


def test_builds_too_large_for_a_layer_are_refused(plugin: PluginProject, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(build, "LAYER_LIMIT", 1024 * 1024)
    add_wheel(plugin.index, "heavy", "py3-none-any", {"heavy/__init__.py": "", "heavy/data.bin": bytes(600 * 1024)})
    add_wheel(plugin.index, "light", "py3-none-any")
    plugin.write(MINIMUM, "heavy", "light")
    plugin.lock()

    refusal = plugin.refusal()

    assert "takes less than 1.0 MiB" in refusal
    assert "heavy (0.6 MiB)" in refusal


def test_a_version_the_lock_does_not_cover_is_refused(plugin: PluginProject) -> None:
    minor = sys.version_info.minor
    plugin.write({"minimum": f"3.{minor - 1}"}, requires=f">=3.{minor}")
    plugin.lock()

    refusal = plugin.refusal()

    assert f"names Python 3.{minor - 1}" in refusal
    assert "requires-python" in refusal


@pytest.mark.parametrize(
    ("requires", "left_out"), [(">=3.8,<3.90", "3.90"), (">=3.8,!=3.90.*", "3.90"), (">=3.8,<4", None)]
)
def test_a_lock_that_leaves_out_a_later_version_is_refused_beside_a_minimum(
    plugin: PluginProject, requires: str, left_out: str | None
) -> None:
    plugin.write(MINIMUM, requires=requires)
    plugin.lock()

    if left_out is None:
        plugin.build()
    else:
        refusal = plugin.refusal()
        assert f"leaves out Python {left_out}" in refusal
        assert "python.versions" in refusal


@pytest.mark.parametrize("versions", [["3.15", "3.14"], ["3.14", "3.14"], [f"3.{n}" for n in range(14, 23)]])
def test_versions_that_reeve_would_not_read_are_refused(plugin: PluginProject, versions: list[str]) -> None:
    plugin.write({"versions": versions})
    plugin.lock()

    assert "one to 8 versions in ascending order" in plugin.refusal()


@pytest.mark.parametrize(
    "python",
    [
        {},
        {"versions": []},
        {"versions": "3.14"},
        {"versions": ["3.14", ["3.15"]]},
        {"versions": ["3.014"]},
        {"minimum": "3.13", "versions": ["3.14"]},
        {"minimum": None, "versions": ["3.14"]},
        {"minimum": "4.0"},
        {"minimum": "3.1000"},
        {"minimum": "3.1\u0663"},
        {"minimum": "3.14\n"},
        {"minimum": 3.13},
        {"minimum": ["3.13"]},
    ],
)
def test_a_manifest_that_names_no_python_is_refused(plugin: PluginProject, python: dict[str, object]) -> None:
    plugin.write(python)

    assert "does not say which Python the plugin needs" in plugin.refusal()


def test_a_manifest_that_is_not_json_is_refused(plugin: PluginProject) -> None:
    plugin.write(MINIMUM)
    (plugin.root / "reeve-plugin.json").write_text("{")

    assert "reeve-plugin.json is not JSON" in plugin.refusal()


def test_a_directory_without_a_plugin_is_refused(plugin: PluginProject) -> None:
    assert "There is no reeve-plugin.json" in plugin.refusal()
    plugin.write(MINIMUM)
    (plugin.root / "main.py").unlink()
    assert "There is no main.py" in plugin.refusal()


def test_an_installation_without_launchers_is_refused(
    plugin: PluginProject, tmp_path: Path, monkeypatch: pytest.MonkeyPatch
) -> None:
    monkeypatch.setattr(build, "LAUNCHERS", tmp_path / "nothing")
    plugin.write(MINIMUM)
    plugin.lock()

    assert "no launcher for linux-x64" in plugin.refusal()


def test_a_computer_without_uv_is_refused(plugin: PluginProject, monkeypatch: pytest.MonkeyPatch) -> None:
    plugin.write(MINIMUM)
    plugin.lock()
    monkeypatch.setenv("PATH", "")

    assert "uv is not installed" in plugin.refusal()
