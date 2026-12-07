# Contributing

## Building and testing

You need the .NET 11 SDK. The Node.js client under `node/` additionally needs Node.js, and the guest SDKs under
`languages/` need their own toolchains (see each README).

```bash
dotnet build Reeve.Sdk.slnx -c Release
dotnet pack Reeve.Sdk.slnx -c Release -o artifacts/nupkg --no-build
```

The unit test projects run without a database or a container:

```bash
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

Build before testing: the tests load the plugin fixtures from `tests/Fixtures`, which the test projects build as
references.

## Pull requests

Open pull requests against `main`. The CI workflow (`.github/workflows/ci.yml`) builds, packs and tests every pull
request and every push to `main`. Add a CHANGELOG entry for user-visible changes.

Renovate keeps NuGet, npm, Cargo, Go and Python dependencies and GitHub Actions versions up to date. Actions are pinned
to full commit SHAs with the version in a trailing comment; Renovate updates both. .NET major versions are bumped by
hand together with the target framework.

## Releasing

1. Move the changes under a new version heading in `CHANGELOG.md` and set `<Version>` in
   `Directory.Build.props` to the same version.
2. Merge to `main`, then push the tag `vX.Y.Z`.

The Release workflow (`.github/workflows/release.yml`) runs in three jobs:

- `build` has a read-only token. It refuses a tag that is not `v` followed by a SemVer version equal to
  `<Version>` in `Directory.Build.props`, and a tagged commit that is not on `main`. It then builds, packs and
  tests (the version comes from `Directory.Build.props`, never from the tag), extracts that version's
  `CHANGELOG.md` section, and uploads the packages and notes as an artifact.
- `publish` runs in the `nuget` environment and is the only job with `id-token: write`. It checks out no code:
  it downloads the artifact and pushes it to nuget.org using trusted publishing.
- `github-release` is the only job with `contents: write`, and creates the GitHub Release for the tag with
  the extracted notes.

A stable version is published once; to correct a bad release, publish the next version.

Publishing needs the `NUGET_USER` Actions variable (the nuget.org account name), a `nuget` environment
(with required reviewers, and deployments restricted to `v*` tags), and a nuget.org trusted publishing policy
for each package id and for this repository's `release.yml` (and the `nuget` environment, if the policy names one).
