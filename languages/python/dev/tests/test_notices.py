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
