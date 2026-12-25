import json
from pathlib import Path

import pytest
from conftest import PluginProject
from index import add_wheel

from reeve_plugin_dev import lock
from reeve_plugin_dev.distributions import Distribution


def notices(plugin: PluginProject) -> str:
    return (plugin.out / "linux-x64/THIRD-PARTY-NOTICES.txt").read_text()


def test_the_notices_name_every_package_with_its_licence_and_the_text_of_it(plugin: PluginProject) -> None:
    add_wheel(
        plugin.index,
        "modern",
        "py3-none-any",
        {"modern/__init__.py": "", "modern-1.0.dist-info/licenses/deep/LICENSE": "Do what is right."},
        "License-Expression: MIT\nLicense-File: deep/LICENSE\n",
    )
    add_wheel(
        plugin.index,
        "older",
        "py3-none-any",
        {"older/__init__.py": "", "older-1.0.dist-info/COPYING": "Copy it."},
        "License: a text\n of two lines\nClassifier: License :: OSI Approved :: BSD License\n",
    )
    add_wheel(plugin.index, "silent", "py3-none-any", metadata="")
    plugin.write({"minimum": "3.13"}, "modern", "older", "silent")
    plugin.lock()

    plugin.build()

    modern, older, silent = notices(plugin).split("=" * 80)[1:]
    assert modern.split("\n\n")[1:] == ["modern 1.0\nLicence: MIT", "Do what is right.", ""]
    assert older.split("\n\n")[1:] == ["older 1.0\nLicence: BSD License", "Copy it.", ""]
    assert "not stated" in silent
    assert "no licence text" in silent


def test_the_notices_name_the_code_a_package_lists_as_its_parts(plugin: PluginProject) -> None:
    rust = {
        "bomFormat": "CycloneDX",
        "components": [
            {"name": "pem", "version": "4.0.0", "licenses": [{"expression": "MIT OR Apache-2.0"}]},
            {
                "name": "asn1",
                "version": "0.25.1",
                "scope": "required",
                "licenses": [{"license": {"id": "BSD-3-Clause"}}],
            },
            {"name": "cc", "version": "1.12.0", "scope": "excluded", "licenses": [{"expression": "MIT"}]},
        ],
    }
    grafted = {
        "bomFormat": "CycloneDX",
        "components": [
            {"name": "openssl", "version": "4.1.1"},
            {"name": "zlib", "licenses": [{"license": {"name": "zlib License"}}, {"license": {"id": "MIT"}}]},
        ],
    }
    add_wheel(
        plugin.index,
        "fast",
        "py3-none-any",
        {
            "fast/speed.so": "",
            "fast-1.0.dist-info/sboms/rust.cyclonedx.json": json.dumps(rust),
            "fast-1.0.dist-info/sboms/deep/grafted.json": json.dumps(grafted),
            "fast-1.0.dist-info/sboms/fast.spdx": "SPDXVersion: SPDX-2.3",
            "fast-1.0.dist-info/sboms/fast.spdx.json": '{"spdxVersion": "SPDX-2.3"}',
        },
    )
    plugin.write({"minimum": "3.13"}, "fast")
    plugin.lock()

    plugin.build()

    assert notices(plugin).split("=" * 80)[1].split("\n\n")[1].splitlines()[2:] == [
        "Contains, as the package states:",
        "  asn1 0.25.1: BSD-3-Clause",
        "  openssl 4.1.1: licence not stated",
        "  pem 4.0.0: MIT OR Apache-2.0",
        "  zlib: zlib License, MIT",
        "  and what its files fast.spdx, fast.spdx.json list",
    ]


def test_the_notices_are_those_of_the_compiled_package_when_one_version_of_python_takes_a_pure_one(
    plugin: PluginProject,
) -> None:
    for platform in ("x86_64", "aarch64"):
        files: dict[str, str | bytes] = {"fast/speed.so": "", "fast-1.0.dist-info/LICENSE-libffi": "Of libffi."}
        add_wheel(plugin.index, "fast", f"cp314-cp314-manylinux_2_17_{platform}", files)
    add_wheel(plugin.index, "fast", "py3-none-any")
    plugin.write({"versions": ["3.14", "3.15"]}, "fast")
    plugin.lock()

    plugin.build()

    assert "Of libffi." in notices(plugin)


def test_a_plugin_adds_what_a_package_does_not_say(plugin: PluginProject) -> None:
    for name in ("fast", "quick", "slow_lamp"):
        add_wheel(
            plugin.index, name, "py3-none-any", {f"{name}/speed.so": "", f"{name}-1.0.dist-info/LICENSE": "Mine."}
        )
    (plugin.root / "notices").mkdir()
    (plugin.root / "notices/slow.txt").write_text("It contains libffi.\n\nCopyright (c) Anthony Green\n")
    more = '[tool.reeve.notices]\nslow-lamp = "notices/slow.txt"\n'
    plugin.write({"minimum": "3.13"}, "fast", "quick", "slow_lamp", more=more)
    plugin.lock()

    plugin.build()

    fast, _, slow = notices(plugin).split("=" * 80)[1:]
    assert "compiled modules, and the package does not list the code in them" in fast
    assert "compiled modules" not in slow
    assert slow.endswith("\n\nMine.\n\nIt contains libffi.\n\nCopyright (c) Anthony Green\n")
    assert not [file for file in plugin.files("linux-x64") if "slow.txt" in file]


@pytest.mark.parametrize(
    ("entry", "reason"),
    [('fsat = "fast.txt"', "does not need the package fsat"), ('fast = "fats.txt"', "fats.txt")],
)
def test_a_notice_that_leads_nowhere_is_refused(plugin: PluginProject, entry: str, reason: str) -> None:
    add_wheel(plugin.index, "fast", "py3-none-any")
    (plugin.root / "fast.txt").write_text("It contains libffi.")
    plugin.write({"minimum": "3.13"}, "fast", more=f"[tool.reeve.notices]\n{entry}\n")
    plugin.lock()

    assert reason in plugin.refusal()


def test_a_package_in_two_versions_of_python_is_named_once(plugin: PluginProject) -> None:
    for n in (14, 15):
        for platform in ("x86_64", "aarch64"):
            tag = f"cp3{n}-cp3{n}-manylinux_2_17_{platform}"
            add_wheel(plugin.index, "fast", tag, {"fast/__init__.py": tag})
    plugin.write({"versions": ["3.14", "3.15"]}, "fast")
    plugin.lock()

    plugin.build()

    assert notices(plugin).count("fast 1.0") == 1


@pytest.mark.parametrize(
    ("place", "source"),
    [
        (
            'archive = { url = "https://user:hunter2@example.org:8443/pure-1.0-py3-none-any.whl?a=1" }',
            "https://example.org:8443/pure-1.0-py3-none-any.whl?a=1",
        ),
        ('wheels = [{ url = "https://hunter2@example.org/a@b.whl" }]', "https://example.org/a@b.whl"),
        (
            'vcs = { type = "git", url = "https://user:hunter2@example.org/pure.git", commit-id = "0df7" }',
            "https://example.org/pure.git@0df7",
        ),
    ],
)
def test_the_source_of_a_package_has_no_user_and_no_password(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch, place: str, source: str
) -> None:
    exported = f'[[packages]]\nname = "pure"\nversion = "1.0"\n{place}\n'
    (tmp_path / "METADATA").write_text("Name: pure\nVersion: 1.0\n")
    for file in ("uv.lock", "pyproject.toml"):
        (tmp_path / file).write_text("")

    def export(*_: object, **__: object) -> str:
        return exported

    monkeypatch.setattr(lock, "uv", export)

    packages = lock.Lock(tmp_path, later_versions_fit=False)

    assert packages.source_of(Distribution(tmp_path, tmp_path, [])) == source
