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

`libreeve` (`src/Reeve.Native`) is built with NativeAOT, which needs `clang` and `zlib1g-dev`. Publish it for the
machine's runtime identifier, link the soname, and run the Rust bindings' tests against it:

```bash
dotnet publish src/Reeve.Native -c Release -r linux-x64 -o artifacts/libreeve
ln -sf libreeve.so artifacts/libreeve/libreeve.so.1
REEVE_NATIVE_LIB_DIR=$PWD/artifacts/libreeve cargo test --manifest-path languages/native/rust/Cargo.toml
```

## Pull requests

Open pull requests against `main`. Add a CHANGELOG entry for user-visible changes.

The CI workflow (`.github/workflows/ci.yml`) runs on every pull request, on every push to `main` and `sdk-split/**`, and
on demand. On a pull request and on a push each job runs only when a path it depends on changed: a change to the
documentation alone runs none of them, and a change to `languages/go` alone runs `sdk-go` and `sonar`. The `changes` job
at the top of `ci.yml` lists the paths behind each job with `dorny/paths-filter`, one list per area (`dotnet`, `node`,
`rust`, `go`, `python`, `native`, `sonar`), and every other job needs it and checks its output. Each list names everything its
job reads, including files outside the job's own folder: the `node` list holds `src/**` and `analyzers/**` because the
Node.js client builds the protocol project, and the `dotnet` list holds `node/tools/**` because `Reeve.Sdk.slnx`
compiles it. When a job starts reading a file from a new place, add that place to its list; when unsure, add it, since an
extra run costs minutes and a missed one lets a break through. A change to `ci.yml` runs every job, and so does a run
started by hand. A push is compared with the last successful `ci.yml` run of a push to `main`, so the areas changed by
a run that was cancelled or failed are tested by the next one; when no such run is an ancestor of the pushed commit,
every job runs. A skipped job counts as passed, and the release workflow accepts a `ci.yml` run of the tagged commit that
concluded `success`; it does not call `ci.yml`. The jobs are:

- `build-and-test`: runs on `ubuntu-26.04`, which has OpenSSL 3.5. It builds `Reeve.Sdk.slnx` in Release with .NET 11,
  checks that the version of `node/package.json` and `node/package-lock.json` equals `<Version>`, checks that the
  canonical capability catalog is up to date, packs the packages and the template package, uploads them as the `nupkg`
  artifact and runs the .NET test projects.
- `plugin-template`: needs `build-and-test` and runs under the same `dotnet` list. It restores the packed packages from a
  local feed that `packageSourceMapping` maps to every package id this repository packs, with nuget.org for everything else. It installs the template from the packed
  `Reeve.PluginTemplate` package and, for each of the five plugin kinds, generates a plugin, restores the `reeve.plugindev` tool, builds, tests and runs `reeve-plugindev validate`.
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
- `sonar`: runs when a path in any other list, in `.github/sonarqube/` or `release.yml` changed, builds
  `Reeve.Sdk.slnx` in Release, runs the unit test projects with OpenCover coverage and sends the result to SonarQube Cloud (project `reeve-iot_reeve-sdk`, organisation `reeve-iot`) with
  `dotnet-sonarscanner`. It also runs the Node.js client tests (Vitest, LCOV report at `node/coverage/lcov.info`, written
  with paths relative to the repository root), the Go tests (`languages/go/coverage.out`) and the Python tests
  (`languages/python/coverage.xml`, from the hash-pinned `coverage` in `languages/python/tools/requirements.txt`) with
  coverage, and reads all three through the settings file. The Rust sources get the scanner's default file analysis and
  report no coverage. `src/Reeve.Native` is left out of coverage: its exports run only inside the NativeAOT library,
  which `sdk-native` tests through the Rust bindings, and that run reports no coverage. The job needs
  the repository or organisation secret `SONAR_TOKEN`; every step is skipped while it is missing. No other job depends
  on it. The project uses the built-in **Sonar way comprehensive** quality profile for every language, and everything else lives in
  `.github/sonarqube/SonarQube.Analysis.xml`, which the scanner reads through `/s:`. The settings exclude the throwaway
  test keys (`tests/Shared/MlDsaVector`, `node/tests/fixtures`), turn off the rules in the first table below for the
  whole repository, and ignore each other Sonar finding that is not a defect for the one rule and path it occurs in
  (the second table). SonarQube's issue filters do not reach the diagnostics it imports from Roslyn, so a
  Roslyn rule (`CA`, `SYSLIB`, `ASP`) that is not a defect is turned off for its path in `.editorconfig` instead.

  No method may exceed a cognitive complexity of 15 (S3776) in any language. The rule is on in SonarQube Cloud and
  reports on the pull request; split the method rather than raising the limit.

  | Rule | Why it is off |
  |---|---|
  | S108 empty block | An empty `catch` of a named exception is the deliberate form here, and the rule asks for a comment, which the code does not carry. Swallowing a generic exception is still caught by S2486. |
  | S3267 loop to LINQ | A plain loop is kept where it allocates less; the choice is not a defect. |
  | S3358 nested ternary | Style only. |
  | S2325 could be static | Duplicates CA1822, which the build already reports. |
  | S3265 bitwise on a non-flags enum | Npgsql composes `NpgsqlDbType.Array` with an element type by bitwise or; that is its API. |
  | S1994 loop counter not in the condition | Flags the `for (var attempt = 1; ; attempt++)` retry form. |
  | S3871 exception type not public | Internal exceptions that never leave the assembly are deliberate. |
  | S1075 hard-coded path | Flags documented default paths and URIs. |
  | S2094 empty class | Flags marker types. |
  | S2699 test without an assertion | Tests prove behaviour through awaited signals and shared helpers that the rule does not recognise. |
  | S3236 caller information passed explicitly | A guard on a member of an argument passes the argument's name, so `ParamName` names a parameter, as S3928 asks. |
  | S6667 exception not passed to the log call | An expected condition, such as a timeout the code waits for or a lost race, is logged as a sentence; its stack trace says nothing. |
  | S107 too many parameters | Constructors take their injected dependencies, and internal helpers take the state they work on explicitly. A parameter object made only to lower the count adds a type without making the code clearer. |

  The rules turned off in the other languages:

  | Rule | Where | Why it is off |
  |---|---|---|
  | S3358 nested conditional | TypeScript, Python | Style only, as in C#. |
  | S107 too many parameters | Python | As in C#. |
  | S7679 shell function parameters assigned to locals | shell | Style only; short functions read `$1` directly. |
  | S8707 path traversal | `languages/python/src/reeve_plugin/__main__.py` | `reeve-plugin scaffold -o <file>` writes where the person who runs it points it; there is no untrusted caller. |

  A rule is turned off here, with its reason in this table, never in the SonarQube Cloud quality profile. A single
  finding that is wrong, or one the code keeps on purpose, is marked as a false positive or won't fix in SonarQube Cloud.

  The rules that are turned off for one path only:

  | Rule | Path | Why it is not a defect |
  | --- | --- | --- |
  | `S1313` | `LanDiscoveryHelper.cs` | `239.255.255.250` is the SSDP multicast group that UPnP fixes. |
  | `S4790` | `DeploySpecBuilder.cs` | SHA-1 derives a name-based (version 5) UUID, not a security digest. |
  | `S4036` (C#) | `src/Reeve.PluginDev` | `reeve-plugindev` runs the author's `dotnet` from `PATH`, as the `dotnet` CLI does. |
  | `S4036` (TypeScript) | `node/tests` | The wire-conformance tests run `dotnet` from `PATH`. |
  | `S6640` | `src/Reeve.Native` | `libreeve` exchanges pointers with C callers; its exports cannot be written without `unsafe`. |
  | `CA1068` | `IDeviceService.cs` | The shipped signatures are frozen; reordering the parameters breaks every plugin. |
  | `CA1873` | `src/Reeve.PluginDev` | The CLI logs at `Information` to the console, where those messages are always on. |
  | `CA2101`, `SYSLIB1054` | `tests/Shared/TestTempRoot.cs` | The test-only `setenv` import marshals UTF-8 explicitly. |
  | `ASP0018` | `KestrelMockGateway.cs` | The mock serves the real gateway route and accepts any instance id. |

  A new finding of the same kind elsewhere is fixed, or gets its own entry in the settings or `.editorconfig` and
  here with its reason.

CI builds with `ContinuousIntegrationBuild`, so every warning fails the build, except the NuGet vulnerability audit warnings (NU1901 to NU1904). The comment analyzer references
Microsoft.CodeAnalysis 4.8 on purpose and Renovate does not update it.

Renovate keeps NuGet, npm, Cargo, Go and Python dependencies and GitHub Actions versions up to date. Actions are pinned
to full commit SHAs with the version in a trailing comment; Renovate updates both. .NET major versions are bumped by
hand together with the target framework.

## Releasing

One version covers every package, the `reeve-plugindev` tool, the template package and the npm client. It is `<Version>`
in `Directory.Build.props`; `node/package.json` and the root of `node/package-lock.json` carry the same value.

1. Move the changes under a new `## <version>` heading in `CHANGELOG.md` and add an empty `## Unreleased` above it. Set
   `<Version>` in `Directory.Build.props`, `version` in `node/package.json` and the version of the root package in
   `node/package-lock.json` to the same version.
   Move the lines of every `PublicAPI.Unshipped.txt` under `src/` into the `PublicAPI.Shipped.txt` beside it, leaving
   `#nullable enable` as the only line of the Unshipped file.
2. Set every SDK package pin under `templates/` to the same version: `Reeve.PluginAbstractions` and
   `Reeve.PluginAuthoring.TestKit` in the `MyPlugin.csproj` and `MyPlugin.Tests.csproj` files, and `reeve.plugindev` in
   each `.config/dotnet-tools.json`. The template job of CI fails when a pin differs from `<Version>`. The
   `ReeveWorkflow.Abstractions` pin in the Trigger and Block `MyPlugin.csproj` equals the lower bound of its range in
   `Directory.Packages.props`, the version the `reeve-plugindev` tool ships, and the template job fails when it
   differs. Renovate does not update these pins; third-party pins under `templates/` stay with Renovate.
3. Merge to `main`, then push the tag `v<version>`.
4. Approve the `nuget` environment when the `publish-nuget` job waits for it. Only a `v*` tag can deploy to that
   environment.
5. After the release is on nuget.org, set `PackageValidationBaselineVersion` in `Directory.Build.targets` for the
   published libraries to that version, so that package validation compares the next packages against it.

The tag starts `.github/workflows/release.yml`, which publishes in this order:

- `verify` refuses the run unless the tag is `v` followed by a SemVer version, equals `v<Version>`, equals the version
  of `node/package.json` and of `node/package-lock.json`, points at a commit on `main`, `CHANGELOG.md` has notes under
  `## <version>`, and a `ci.yml` run for the tagged commit concluded `success`. It also checks, before anything is
  published, that no NuGet package of the SDK at that version is on nuget.org, that the npm version is not on npm, and
  that the WIT package version in `wit/reeve-plugin.wit` is absent from `ghcr.io/reeve-iot/reeve-wit`, published
  with the same layers (`reeve-plugin.wit` and `README.md`, with their media types and digests), or is `1.0.0` with
  the content it had before the SDK split in a stable release, the sanctioned overwrite (`tools/wit-state.sh` pins
  that content by digest). It records the sha256 of `tools/wit-state.sh`, `wit/reeve-plugin.wit` and `wit/README.md`.
  A heading in the changelog may carry a date after the version.
- `build` builds `Reeve.Sdk.slnx`, checks the capability catalog, runs the .NET test projects that CI runs, and packs
  every NuGet package, with its symbol package, and the `Reeve.PluginTemplate` template package. `build-npm` lints,
  builds and tests the Node.js client and packs it. Nothing is published before both succeed.
- `publish-nuget` runs in the `nuget` environment, which requires a reviewer, and logs in to nuget.org with trusted
  publishing as the `NUGET_USER` repository variable. It pushes every package without `--skip-duplicate`, so a version
  that is already on nuget.org fails the job.
- `publish-npm` and `publish-wit` run after `publish-nuget`. `publish-npm` publishes `@reeve-iot/workload-client` with
  npm trusted publishing and provenance; a prerelease version goes to the `next` tag. `publish-wit` pushes `wit/` to
  `ghcr.io/reeve-iot/reeve-wit`, tagged with the WIT package version declared in `wit/reeve-plugin.wit`, which has its
  own ABI version and does not follow `<Version>`, and tagged `latest` for a stable release. `verify` fails when that
  WIT version is already published with different content: a change to the WIT package needs a new WIT package
  version. The one exception is `1.0.0` holding its pre-split content, which a stable release overwrites; it applies only
  while `1.0.0` holds that content. When the content is identical, `publish-wit` is skipped and `latest` is left as
  it is. `publish-wit` first checks the three files against the hashes `verify` recorded, then runs `tools/wit-state.sh`
  again in a step without the registry token, and only then logs in to ghcr and pushes.
- `github-release` creates the GitHub release with the notes of the version from `CHANGELOG.md`, once the three publish
  jobs have succeeded.

Each job holds only the permissions it needs. The jobs that run repository code have a read-only token and no OIDC
permission; the publish jobs run no repository code except that `publish-wit` runs `tools/wit-state.sh`, checked
against the hash `verify` recorded. No job retries or continues on error. A run that fails after
`publish-nuget` is continued with "Re-run failed jobs", never "Re-run all jobs": a second `publish-nuget` fails on the
packages that are already on nuget.org.

A stable version is published once; to correct a bad release, publish the next version.
