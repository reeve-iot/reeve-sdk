# reeve-plugin-dev

The command `reeve-python` makes and builds [Reeve](https://github.com/reeve-iot/reeve) plugins written in Python. It needs
[`uv`](https://docs.astral.sh/uv/) 0.14 or newer and no compiler. One computer
builds for `linux-x64` and `linux-arm64`.

## A new plugin

```bash
version=1.15.0
release=https://github.com/reeve-iot/reeve-sdk/releases/download/v$version
uvx --from $release/reeve_plugin_dev-$version-py3-none-any.whl reeve-python new acme-lamp
```

`new` makes the directory with a plugin that passes its checks: code, manifest, tests, `uv.lock` and a GitHub workflow. The
name of the directory becomes the `pluginTypeId`, so it has lower-case letters, digits and single hyphens. A directory
that is not empty is refused.

`reeve-plugin` and `reeve-plugin-dev` are files of a [release of the SDK](https://github.com/reeve-iot/reeve-sdk/releases) and
in no package index, so never install them by their name alone. The plugin gets both from the release of the command:
`pyproject.toml` has their versions and, in `[tool.uv.sources]`, their addresses. For a newer release change both and run
`uv lock`. In the plugin the command is `uv run reeve-python`.

`--packages` names another place with both wheels, a directory or an address. A plugin that others build needs an address,
because a directory goes into `pyproject.toml` and `uv.lock` with its path on this computer.

## A build

```bash
uv lock
uv run reeve-python build --out build
reeve-plugindev pack --build linux-x64=build/linux-x64 --build linux-arm64=build/linux-arm64 ...
```

`build` reads the directory of a plugin, the current one or `--project`:

| File | |
|---|---|
| `reeve-plugin.json` | The manifest, with `python-plugin` as `executable`. Its member `python` says which versions the packages are for |
| `pyproject.toml`, `uv.lock` | The packages the plugin needs, `reeve-plugin` among them. Only what the lock names is installed. Every hash is checked, and a lock without one is refused. Dependency groups are left out |
| `main.py` | The plugin. Every other `*.py` beside it, and every directory with an `__init__.py`, goes into the build too, except `tests` and `conftest.py` |

## Compiled packages

With `"python": { "minimum": "3.13" }` the plugin runs on every later version, so a package must be pure Python or built
for the stable ABI. The packages are those the lock names for the minimum: one that only a later version needs is
not among them. A plugin with such a package lists its versions. `requires-python` in `pyproject.toml` must not leave out a
later version either.

With `"python": { "versions": ["3.14", "3.15"] }` packages may be built for one version. A package whose
wheel for the first version fits the later ones too lies once in `packages`, any other one in `packages-cp314` and
`packages-cp315`.

Every package needs a wheel for both platforms that runs with glibc 2.40 or older. One that has only its source is
refused, unless it is pure Python and `pyproject.toml` names it:

```toml
[tool.reeve]
build-from-source = ["some-package"]
```

`uv` then builds it with the tools the package asks for, which are not in the lock. A package from a directory or from
Git has no wheel either and is named in the same way. The workflow that `new` writes runs `uv` with `--no-build`, so that no
package runs code of its own while it is installed; a plugin with such a package takes the option out.

## What a build holds

The launcher `python-plugin`, the plugin, its packages without their `tests` directories, type stubs and command line
programs, and `THIRD-PARTY-NOTICES.txt`, see [licences](#licences). Both
builds together must stay below 50 MiB. A `.pth` file of a package goes along, but Python does not run it in a plugin, so a
package that needs one does not work.

Compiled modules come without their debug information and symbol table, which only debuggers read. What a process loads stays
the same, byte for byte, and `RECORD` states the hash and the size of the smaller file. A module that is laid out in an
unusual way stays as it is.

## Licences

`THIRD-PARTY-NOTICES.txt` has the licence of every package, the address of its source and the licence texts in its
`dist-info`. A compiled module often contains other libraries too:

- When the package lists them in a CycloneDX file in `dist-info/sboms`, the notices name each with its version and licence, without
  those that were only needed to build it. Such a list has no licence texts.
- When it has no list, the notices say so. A list in another format is named but not read.

Many licences ask for their text and the copyright line, so look at what the notices of a build say. What is missing you
write into a file of the plugin and name it in `pyproject.toml`:

```toml
[tool.reeve.notices]
some-package = "notices/some-package.txt"
```

The text follows the licences of that package. The path is relative to `pyproject.toml`, and several plugins can share a file.
A name that is no package of the plugin and a file that is not there are refused. Whether a text is complete the build
cannot know, and it does not refuse a package without one.

## The launcher

The package holds the launcher of both platforms, which is not in the repository. Build it before the wheel, with
`gcc` for both platforms installed:

```bash
languages/python/build-launcher.sh languages/python/dev/reeve_plugin_dev/launcher
uv build --wheel languages/python/dev
```

## The template

`reeve_plugin_dev/template` holds what `new` copies. Its code, manifest and settings are links to the files of the
[example](https://github.com/reeve-iot/reeve-sdk/tree/main/languages/python/example), from which `new` takes out the workflow
block in `kelvin.py`; only the workflow file is its own.
