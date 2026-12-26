# CLAUDE.md

This file guides Claude Code and contributors working in this repository. [README.md](README.md) introduces the SDK and
[CONTRIBUTING.md](CONTRIBUTING.md) covers building, pull requests and releases, and
[docs/architecture/constraints.md](docs/architecture/constraints.md) states the compatibility rules the build enforces.

## What this repository is

The Reeve plugin SDK: the plugin ABI and contracts, the adapter and discovery wire protocols, the packaging contract, the
`reeve-plugindev` tool, the plugin template, the Node.js workload client and the testing
helpers. The platform ([reeve-iot/reeve](https://github.com/reeve-iot/reeve)) and every plugin repository consume it as
NuGet packages. Nothing here references the platform or a sibling checkout: a cross-repository problem is fixed by
releasing a package or raising a minimum version.

## Build and test

```bash
dotnet build Reeve.Sdk.slnx -c Release
dotnet run --project tools/contracts-codegen -c Release --no-build -- check
dotnet run --project tools/native-codegen -c Release --no-build -- check
dotnet pack Reeve.Sdk.slnx -c Release -o artifacts/nupkg --no-build
dotnet test tests/Reeve.PluginPackaging.Tests -c Release --no-build
```

The projects target `net11.0`, so you need the .NET 11 SDK. Run the test projects your change can reach rather than all
of them. Restore uses nuget.org only. After a change to the canonical device records in `Reeve.Contracts`, run the
codegen with `generate` instead of `check` and commit the regenerated `CanonicalCapabilityCatalog.g.cs`.
After that, and after a change to the operations or records in `Reeve.PluginNative` or to `reeve.h`, run
`tools/native-codegen` with `generate` and commit what changed under `native/`.

## Rules to read before changing code

- A project in this repository references only other projects here and NuGet packages. It never references host code.
- The packages keep their ids. A public member is added without changing an existing signature.
- A record that plugins construct (`DeviceEventPayload`, `CameraMediaOrigin` and their kind) grows by `init`
  properties, never by a new positional parameter: a positional widening makes every older plugin throw
  `MissingMethodException`. The canonical device records in `Reeve.Contracts` follow the same rule: their primary
  constructors are frozen, and a new member of an existing record is an init-only property.
- A project that a plugin, or a plugin's test project, references sets `ReevePluginFacing=true`. `REEVE0101` then refuses
  `Reeve.Workloads` packages, `Reeve.PluginDeployment` and `Reeve.PluginObservation` anywhere in its closure.
- Every published library keeps `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt`. A public member added to one goes
  into its `PublicAPI.Unshipped.txt`, and the release commit moves the lines into `PublicAPI.Shipped.txt`.
- A project under `src/` grants `InternalsVisibleTo` to nobody (`REEVE0102`). A type that only tests use is internal and
  its tests go through the public entry points.
- Generated files are never edited by hand.

## Engineering principles

Refuse rare cases instead of building mechanisms for them. Before adding a fallback, recovery path, retry, second check,
compatibility shim or tolerant reader, ask how often the case really occurs. If it is extremely rare, or only
hand-crafted input reaches it, detect it, refuse it with a clear error that says what to do, and document the refusal.

Source code carries no comments. Do not add any: names, types and tests carry the meaning. The exceptions are tool and
compiler directives, documentation comments on the public API of published packages, and licence headers of vendored
files. For C# the build enforces it (`REEVE0103`, an error): it reports `//` and `/* */` comments, including one after a
directive such as `#pragma ... // reason`. It allows preprocessor and pragma directives, generated files and
documentation comments (`///`, `/** */`) only on a declaration that is visible outside its assembly: a public or
protected type or member, nested ones included, or an explicit interface implementation inside such a type. A documentation comment inside a body or on a private or internal
declaration is reported. A vendored file is exempted by an `.editorconfig` section for its path. TypeScript sources are not checked by the build, so the rule
stays a review rule there.

When review finds a serious defect, fix its cause and every other place that relies on the same assumption, not only the
line that showed it. When a plan disagrees with the code, the code wins.

Never claim a build or a test passed without the output that shows it. If you could not run something, say so.

## Tests

A test proves behaviour, never a value: assert what the code does, not that a constant holds its literal or that a file
contains a line. Never write a test that reads source or project files and matches a pattern. No fixed sleeps and no
wall-clock assertions; use fake time or an awaited signal. Tests use xUnit v3 and AwesomeAssertions. A test that needs
a database or a container does not belong in the unit projects. The ABI guards in `Reeve.Contracts.Tests` assert literals
on purpose: the ordinals and constructor signatures they freeze are the contract.

## Documentation

Update the documentation a change affects in the same pull request, and add a `CHANGELOG.md` entry for a user-visible
change. Describe the system as it is now, without history. Use no internal hostnames, private addresses, home paths or
credentials, in docs or anywhere else in a diff. Do not commit plans, task lists, notes or scratch files.

## Pull requests

Open a pull request against `main` when the branch is finished and its tests pass, and push follow-up commits rather
than force-pushing during review. Leave the Claude Code session link out of pull request descriptions, comments and
reviews, and end a description written by Claude with:

`🤖 Generated with [Claude Code](https://claude.com/claude-code)`
