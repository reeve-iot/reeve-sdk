# Contributing

## Building and testing

You need the .NET 11 SDK. The Node.js client under `node/` additionally needs Node.js 26, and the guest SDKs under
`languages/` need their own toolchains (see each README).

```bash
dotnet build Reeve.Sdk.slnx -c Release
dotnet run --project tools/contracts-codegen -c Release --no-build -- check
dotnet pack Reeve.Sdk.slnx -c Release -o artifacts/nupkg --no-build
```

`CanonicalCapabilityCatalog.g.cs` under `src/Reeve.Contracts/Devices/Canonical/Generated/` is generated from the
canonical device records in `Reeve.Contracts` and is never edited by hand. `check` regenerates it in memory and exits
with 1 when the committed file differs. After changing the canonical records, regenerate and commit it:

```bash
dotnet run --project tools/contracts-codegen -c Release -- generate
```

The unit test projects run without a database or a container; `Reeve.PluginDev.IntegrationTests` needs network access
to nuget.org:

```bash
dotnet test tests/Reeve.CommentAnalyzer.Tests -c Release --no-build
dotnet test tests/Reeve.Contracts.Tests -c Release --no-build
dotnet test tests/Reeve.Adapters.Protocol.Tests -c Release --no-build
dotnet test tests/Reeve.Adapters.Protocol.ReflectionFree.Tests -c Release --no-build
dotnet test tests/Reeve.PluginAuthoring.Tests -c Release --no-build
dotnet test tests/Reeve.PluginAuthoring.TestKit.Tests -c Release --no-build
dotnet test tests/Reeve.PluginDeployment.Tests -c Release --no-build
dotnet test tests/Reeve.PluginPackaging.Tests -c Release --no-build
dotnet test tests/Reeve.PluginDev.Tests -c Release --no-build
dotnet test tests/Reeve.PluginDev.IntegrationTests -c Release --no-build
dotnet test samples/HelloWorldPlugin.Tests -c Release --no-build
```

The signature tests need ML-DSA, which means Linux with OpenSSL 3.5 or newer (Ubuntu 26.04 or newer) or Windows; on a platform without it they
fail instead of skipping.

Build before testing: the tests load the plugin fixtures from `tests/Fixtures`, which the test projects build as
references.

## Pull requests

Open pull requests against `main`. Add a CHANGELOG entry for user-visible changes.

The CI workflow (`.github/workflows/ci.yml`) runs on every pull request, on every push to `main` and `sdk-split/**`, and
on demand. It has these jobs:

- `build-and-test`: runs on `ubuntu-26.04`, which has OpenSSL 3.5. It builds `Reeve.Sdk.slnx` in Release with .NET 11,
  checks that the canonical capability catalog is up to date, packs the packages, uploads them as the `nupkg` artifact
  and runs the .NET test projects.
- `plugin-template`: restores the packed packages from a local feed that `packageSourceMapping` maps to every package id
  this repository packs, with nuget.org for everything else. It installs the template and, for each of the five plugin
  kinds, generates a plugin, restores the `reeve.plugindev` tool, builds, tests and runs `reeve-plugindev validate`.
  A template pin that differs from `<Version>` fails the job.
- `sdk-rust`: builds and tests `languages/rust` with the stable toolchain, builds every example for
  `wasm32-unknown-unknown` and checks the exports of each module with `tools/wasm-export-check.pl`.
- `sdk-go`: tests `languages/go` and builds every example with TinyGo in the `tinygo/tinygo` image, then checks
  the exports.
- `sdk-python`: builds the image from `languages/python/tools/Dockerfile.extism-py`, runs the pytest suite in it and
  compiles every example and the cache probe with `extism-py`, then checks the exports.
- `node-client`: with Node.js 26 and .NET 11, runs `npm ci`, `npm run lint`, `npm run build` and `npm run test:all`,
  which includes the wire-conformance tests against `Reeve.Adapters.Protocol` and its mock gateway, and
  `npm pack --dry-run`. A missing .NET SDK or protocol project fails the run.

CI builds with `ContinuousIntegrationBuild`, so every warning fails the build, except the NuGet vulnerability audit warnings (NU1901 to NU1904). The comment analyzer references
Microsoft.CodeAnalysis 4.8 on purpose and Renovate does not update it.

Renovate keeps NuGet, npm, Cargo, Go and Python dependencies and GitHub Actions versions up to date. Actions are pinned
to full commit SHAs with the version in a trailing comment; Renovate updates both. .NET major versions are bumped by
hand together with the target framework.

## Releasing

1. Move the changes under a new version heading in `CHANGELOG.md` and set `<Version>` in
   `Directory.Build.props` to the same version.
   Move the lines of every `PublicAPI.Unshipped.txt` under `src/` into the `PublicAPI.Shipped.txt` beside it, leaving
   `#nullable enable` as the only line of the Unshipped file.
2. Set every SDK package pin under `templates/` to the same version: `Reeve.PluginAbstractions` and
   `Reeve.PluginAuthoring.TestKit` in the `MyPlugin.csproj` and `MyPlugin.Tests.csproj` files, and `reeve.plugindev` in
   each `.config/dotnet-tools.json`. The template job of CI fails when a pin differs from `<Version>`. Renovate does
   not update these pins; third-party pins under `templates/` stay with Renovate.
3. Merge to `main`, then push the tag `vX.Y.Z`.
4. After the release is on nuget.org, set `PackageValidationBaselineVersion` in `Directory.Build.targets` for the
   published libraries to that version, so that package validation compares the next packages against it. The 1.4.0
   release is the first from this repository and has no baseline.

The release workflow is not present in this repository yet; releases will follow the procedure above once it is added.

A stable version is published once; to correct a bad release, publish the next version.
