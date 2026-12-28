# reeve-plugindev: CLI reference

`reeve-plugindev` is a .NET tool for plugin authors. It rebuilds and reloads a plugin while you work, runs the
pre-flight checks locally, validates and renders a deployment manifest, replays adapter frames against an
observer, and packs and signs a plugin for release, whether it is a .NET assembly or a native program. It is published on nuget.org as the `Reeve.PluginDev` dotnet tool, at the
same version as the SDK packages.

The tool is a thin wrapper around `dotnet build`, `dotnet test` and an HTTP client that drives the host's existing
reload endpoint. There is no separate hot-reload path: whatever `watch` triggers also happens when an operator clicks
"Reload" in the admin UI, so the development loop matches production.

## Install

```bash
dotnet tool install -g Reeve.PluginDev
reeve-plugindev --help
```

To pin the tool per repository, use a tool manifest. `dotnet tool restore` then installs it on any machine:

```bash
dotnet new tool-manifest
dotnet tool install Reeve.PluginDev --version <sdk-version>
dotnet tool run reeve-plugindev --help
```

Use the tool at the version of the SDK the plugin builds against, or newer. In CI, install it into a local directory:

```bash
dotnet tool install Reeve.PluginDev --version <sdk-version> --tool-path "$PWD/.reeve-tools"
export PATH="$PWD/.reeve-tools:$PATH"
```

The tool runs on the .NET 11 runtime and the ASP.NET Core 11 runtime, because it loads the host's own plugin loader,
which references `Microsoft.AspNetCore.App`. The `mcr.microsoft.com/dotnet/sdk:11.0` image has both, and a
runtime-only `dotnet/runtime` image does not. The tool does not roll forward to a newer major version. What `pack`
strips and checks is judged against the shared framework of the runtime the host runs, and a tool executing on
another major would judge a different one.

## Subcommands

### `watch`: rebuild on change, drive reload

```bash
reeve-plugindev watch \
    --project <path-to-plugin-csproj-folder> \
    --backend http://localhost:5299 \
    --instance <instance-guid> \
    [--debounce-ms 250] \
    [--auth-header "Bearer <token>"]
```

- A debounced file watcher observes `*.cs` and `*.csproj`, excluding `bin/` and `obj/`.
- On each batch, `watch` runs `dotnet build <project>` and waits for it.
- After a successful build it POSTs to `<backend>/api/plugins/instances/<instance>/reload`, the same endpoint the
  admin interface calls.
- It prints the response body, so a reload the host refuses before it stops the running instance (a manifest that is
  missing, a declaration that differs from the build, a build the pool cannot load, a version floor above the host
  under `Enforce`) answers 409 and shows its reason in the terminal. The instance keeps running and its occurrence
  carries the refusal's code.

### `validate`: run pre-flight on a manifest + DLL pair locally

```bash
reeve-plugindev validate \
    --manifest <path-to-reeve-plugin.json> \
    --dll <path-to-plugin.dll> \
    [--sdk-version <version>] [--metadata-only]
```

- `--sdk-version` defaults to the version of the `Reeve.PluginAbstractions` the tool was built with. The manifest's
  `minSdkVersion` is the SDK version a build needs, and the tool judges it against `--sdk-version` with the rule the
  host applies (see [constraints](architecture/constraints.md#the-sdk-floor)): the same major version and a floor at or
  below it. A refusal carries the host's reason code and message: `sdk_too_old`, `sdk_major_mismatch`, or
  `sdk_floor_missing` for a manifest without `minSdkVersion`, as a plugin built before the SDK split is. A manifest that
  declares both names, or a `compatibility` block beside `minSdkVersion`, is rejected as `invalid_manifest`, and a
  `--sdk-version` that is not a version as `preflight_sdk_version_invalid`. The floor is judged before the target
  framework and the shared assembly versions. For a built manifest with a `deps.json` beside the DLL, a floor below
  the `Reeve.PluginAbstractions` version in it, or in another major, is rejected as `sdk_floor_below_build`.
- A manifest over 1 MiB is rejected first, in both modes, with `manifest_too_large` and exit code 3, the cap the
  install applies.
- It runs the manifest through the manifest reader the backend's install uses (`invalid_manifest` and the other install
  reasons), which ships in the SDK, so every check that reads only the document runs here too, with a source
  manifest's placeholder `sha256` (`REPLACED_BY_CI`) replaced by the hash of `--dll`, and a `deployment` section is
  judged by the rule the install applies. It then runs the tool's own pre-flight against the DLL, through
  `MetadataLoadContext`, so no plugin code executes.
- It then reads the `declared` section as the install reads it, in both modes and before the comparison below. A section
  the install's reading of the manifest refuses is rejected with `invalid_declaration` and the backend's reason. The
  tool's reading of the section does not judge the parts as the install does: it passes an alert
  subscriber name declared twice, and a block with a port that is both an input and an output or a shape the workflow
  library refuses, which the install refuses. A built manifest, one that names `builds` or whose `sha256` is not the
  placeholder `REPLACED_BY_CI`, without the section is rejected with `declaration_missing`. A source manifest, one with
  no `builds` and the placeholder `sha256`, wherever it lies, passes without the section and the tool writes one line to
  standard error: the manifest has no declared section, `pack` or the build writes it, and a host refuses a release
  without it. The manifest in a build directory stays a source manifest, because `declare` leaves the placeholder as it
  is. `pack` does not change it: it writes the built manifest to `<out>/reeve-plugin.json`, and the install gate's
  judgement of the declaration is made for that file.
- Unless `--metadata-only` is given, it then loads the plugin's code in this process with the pool host's describer, as
  `declare` does, and compares what the code declares with the manifest's `declared` section. A build `declare` would
  refuse, among them a plugin that uses a host type the tool's SDK does not have (`preflight_host_type_missing`), is
  rejected with `declaration_failed`. A section that differs from the code is rejected with
  `declaration_mismatch`, naming the member path of the first difference and no
  value ("The manifest's declaration differs from the code at `factory.displayName`. Pack the plugin again.").
  `--metadata-only` skips the comparison, so no plugin code runs.
- An assembly with no `IPluginFactory` passes when it exports a workflow block or alert subscriber registration,
  as a `Block` plugin does. Its manifest's SDK floor is still checked.
- It refuses a `pluginTypeId` that contains `:` or is `.` or `..` (`preflight_reserved_storage_namespace`), as the
  host does at install.
- It prints `{"status":"ok"}` on success (exit 0) or the structured `PreflightValidationFailure` JSON on rejection
  (exit 3), for the declaration codes too. It contacts no backend and uploads nothing.

#### `validate` for a native plugin

```bash
reeve-plugindev validate \
    --manifest <path-to-reeve-plugin.json> \
    --build linux-x64=<directory> [--build linux-arm64=<directory>] \
    [--sdk-version <version>]
```

A manifest that names an `executable` belongs to a [native plugin](#pack-for-a-native-plugin) and is checked with
`--build` instead of `--dll`. No plugin code runs. `--build` names your build directories for the source manifest, and
the directories in the output of `pack` for the manifest that `pack` wrote, which has `builds`. The checks are:

- the manifest reader of the install, the rules for `pluginTypeId` and the SDK floor, with the codes above;
- the `declared` section, which a source manifest must have too (`declaration_missing`, `invalid_declaration`);
- the program and the libraries in each directory, with the checks `pack` makes. For a manifest with `builds` the SHA-256
  of the program must be the declared one, and the `reeve-native.json` beside it must be there and name the same
  `pluginTypeId`, `version`, `executable`, `python` and `declared` as the manifest. The code is
  `preflight_native_build_invalid`;
- for a [plugin in Python](#pack-for-a-plugin-in-python), that `minSdkVersion` is 1.15.0 or newer (`invalid_manifest`).

### `test`: run the plugin's test project

```bash
reeve-plugindev test --project <path-to-plugin-csproj-folder>
```

A wrapper around `dotnet test <project>/tests`. Authors normally run `dotnet test` directly. In the folder of a native
plugin that has a `Cargo.toml` it runs `cargo test`; for any other native plugin it exits with 2 and asks you to run the
tests with the plugin's own build tool.

### `deploy validate` and `deploy render`: check a sidecar deployment

```bash
reeve-plugindev deploy validate <manifest> [--schema <path>]
reeve-plugindev deploy render <manifest> --provider kubernetes|compose|manual [--out <dir>] \
    [--gateway-url <url>] [--reveal-token] [--params <json>] [--plugin-type-id <id>]
```

`validate` checks the manifest's `deployment` section offline against the published `deployment.schema.json`
(embedded in the tool, `--schema` overrides it), the strict parser of the `reeve-workloads` library and the Reeve extension validator. It prints PASS or FAIL with pointer
paths, and exits 0 when valid and 1 when not. `render` produces the deployment artifacts (Kubernetes objects, a
Compose service or Helm values) from the same desired-spec and renderer registry the backend's Manual provider uses. A
revealed token is the placeholder `rwt_PLACEHOLDER`, never a real credential. Extra trusted root certificates come from
the `Tls__TrustedCaCertificates` environment variable as a single-line PEM with line breaks written as `\n`. A native
plugin cannot deploy workloads, so both refuse a manifest that names an `executable`.

### `observe replay`: prove an adapter observer

Replays a frame file into two copies of your plugin in memory: the owner receives every frame the way the host delivers it
(private kinds through the data-frame ingestor, `state`, `discovered` and snapshot frames through the telemetry
ingestor), the follower observes the frames of the kinds the plugin replicates, and the tool compares what the follower builds with what the owner builds.
It needs no Redis and has no transport options; the transport between replicas is the host's and is not covered by the
replay. See [proving your observer](https://github.com/reeve-iot/reeve/blob/main/docs/development/plugin-authoring.md#proving-your-observer-reeve-plugindev-observe-replay).

### `declare`: write what a build declares into its manifest

```bash
reeve-plugindev declare --manifest <path>
```

- The manifest's directory is the root. Without `builds` the tool describes `<root>/<dllAssetName>`; with `builds` it
  describes `<root>/<targetFramework>/<dllAssetName>` for every entry and refuses builds that declare different
  things, naming both frameworks and the member path of the first difference.
- It loads the build the way the plugin host does, reads the factory, the workflow blocks and the alert
  subscribers, and writes the result into the manifest's `declared` section. Every other member keeps its place. The
  file is written indented with a final newline, and it is not touched when the text does not change.
- It refuses, with `declare: <reason>` on stderr and exit code 1, a build that needs an assembly that is neither among
  its files nor provided by the plugin host (the message names it), a build that uses a type of a host-shared assembly
  that the tool's SDK does not have (`preflight_host_type_missing`, the message names the type), an assembly that
  exports more than one plugin type, a plugin type id that differs from the manifest's, a build that references a newer
  `Reeve.PluginAbstractions` than the tool carries, a factory that fails to describe itself, a build whose types do not
  all load, and a declaration the backend's readers or its checks on a factory would refuse, which the message starts
  with `invalid_declaration:`.
- It refuses the manifest of a native plugin: the author writes that `declared` section.
- What the plugin host provides is computed from the tool's own SDK: the assemblies in the SDK's host-shared list
  (`Reeve.PluginPackaging`), every assembly they reference transitively that ships beside the tool, and the shared frameworks the tool
  runs on.

### `pack`: publish one build per target framework

```bash
reeve-plugindev pack \
    --project <path-to-plugin.csproj> \
    [--manifest <path>] [--out reeve-plugin-pack] \
    (--key <pem> [--signed-by <label>] | --unsigned) [--version <semver>]
```

- It publishes each evaluated target framework into `<out>/<tfm>/`, strips the host-shared assemblies and what is
  reachable only through them, deletes the debug symbols (`.pdb`), and writes `<out>/reeve-plugin.json` (with
  `builds`) and `<out>/layer.tar`.
- `--version` defaults to the `GITHUB_REF_NAME` environment variable when `GITHUB_REF_TYPE` is `tag` (a `cast/v1.2.3`
  or `v1.2.3` tag is read as `1.2.3`), then to the manifest's `version`. Anything that is not SemVer is refused.
- Exactly one of `--key` and `--unsigned` is required. `--unsigned` writes builds without a signature and prints a
  warning on stderr. A host that requires signatures refuses such a release. Any other host records it as unsigned
  and, on an update from a verified release, raises the critical `signature_dropped` anomaly.
- `--key` is an ML-DSA-65 private key (FIPS 204) in PKCS#8 PEM, the file `openssl genpkey -algorithm ML-DSA-65 -out
  key.pem` writes with OpenSSL 3.5 or newer. Any other key, an Ed25519 key included, is refused with that command.
  Each build's signature is the base64 of the ML-DSA-65 signature, in pure mode with an empty context, over the UTF-8
  text `reeve-build-v2:<build digest>:<manifest digest>` (4412 base64 characters). The build digest is the digest of
  the listing of every file in that build's directory. The manifest digest is the lowercase hex SHA-256 of the RFC 8785
  (JCS) canonical JSON of `reeve-plugin.json` without its top-level `signature` and `manifestSha256`, and with `builds`
  replaced by an array that holds only this build's entry, itself without `signature` and `manifestSha256`. The
  signature therefore covers the top-level fields (`permissions`, the sidecar images, `version`) and this build's
  `minSdkVersion`, `targetFramework` and `sha256`, and nothing of the other builds, so adding a build does not
  invalidate another build's signature. Reordering members or changing whitespace changes nothing. `pack` writes the
  manifest digest into each build as `manifestSha256`. A signed `pack` refuses a manifest that holds a number that is
  not an integer within ±2^53 (written without a fraction or an exponent), and one that repeats a member name anywhere,
  `builds` included; the message names the member to change. An unsigned `pack` does not check either. A
  `reeve-build-v1:` signature is not accepted. The base64 public key a host trusts, the 1952 raw bytes, is
  `openssl pkey -in key.pem -pubout -outform DER | tail -c 1952 | openssl base64 -A`. `pack` needs a platform where .NET
  has ML-DSA-65: Linux with OpenSSL 3.5 or newer (Ubuntu 26.04 or newer) or Windows with ML-DSA in CNG, not macOS.
  Elsewhere it refuses `--key` and tells you to sign in CI. An encrypted key is refused; `openssl pkey -in encrypted.pem
  -out key.pem` writes an unencrypted copy. ML-DSA signing is hedged, so two signed packs of the same input differ
  in their signatures, in `reeve-plugin.json`, in `layer.tar` and in the digest of the pushed artefact; an unsigned pack
  is reproducible.
- `--signed-by` sets the manifest's `signedBy` label, replacing one in the committed manifest. Without it a committed
  `signedBy` is kept, and with neither, `--key` is refused. The host compares the label with the one on the trusted
  key and flags a release whose label differs from the previous one, so a repository that signs with the `reeve` key
  passes `--signed-by reeve` on every release.
- `pack` needs a committed `minSdkVersion` in the source manifest, the lowest Reeve SDK version the plugin runs on, and
  writes `minSdkVersion` in each build as the higher of that value and the `Reeve.PluginAbstractions` version in the
  build's `deps.json`. A source manifest that declares `minBackendVersion`, the name from before the SDK split, is
  refused with a message that names the rename to `minSdkVersion`, and so is a `compatibility` block, and nothing is
  built. A committed floor in another major version than the `Reeve.PluginAbstractions` the project references is
  refused too.
- `pack` needs `pluginTypeId` in the source manifest and publishes with `-p:ReeveDeclareOnBuild=false`, so a build step
  that declares does not run inside it. After publishing and stripping each build it describes the entry assembly
  with the pool host's describer, as `declare` does, and refuses what `declare` refuses (an assembly it does not ship
  and the plugin host does not provide, a host type the tool's SDK does not have (`preflight_host_type_missing`), a
  newer `Reeve.PluginAbstractions` than the tool's own, several exported plugin types, a factory whose type id is not
  the manifest's, a describer failure, a declaration the readers refuse, which the message starts with
  `invalid_declaration:`). Loading runs the build's code: its `IPluginRegistration`, the factory's properties and any
  static constructors they reach.
- The builds of one release must declare the same thing. `pack` writes that declaration as the manifest's `declared`
  section and refuses frameworks that differ, naming both and the member path of the first difference
  (`factory.description`) but no value. Every framework is described in one process, so only code that differs between
  frameworks is caught; a text read from the environment or the runtime is recorded as the packing machine answers it.
  The source manifest is never written.
- The written manifest is parsed as the backend parses it. A problem in `declared` is refused as
  `invalid_declaration`, and a manifest over 1 MiB, measured as written (indented), as `manifest_too_large`.
- From the declared factory `pack` applies the install check to the manifest's `hosts` and the factory's
  `RequestedHosts`: each token must name exactly one `Text` or `Password` field of its `ConfigurationSchema`. A refusal
  names the fault code (`UndeclaredField`, `AmbiguousField`, `UnsupportedFieldType`, `ConflictingModes` for one field
  read as both a URL and a host, `NoFactory` for a declaration without a factory) and writes nothing to `--out`. A
  malformed token or an unknown mode is refused as `invalid_manifest` by the manifest parser.
- The host's rules for tokens are in [config host tokens](https://github.com/reeve-iot/reeve/blob/main/docs/reference/plugins.md#config-host-tokens).
- `--out` is created if absent and replaced only when it holds a previous `pack` output. Any other content makes
  `pack` refuse before it publishes. Every refusal exits with code 1. The
  [authoring guide](https://github.com/reeve-iot/reeve/blob/main/docs/development/plugin-authoring.md#publishing-builds-for-several-runtimes-reeve-plugindev-pack) lists what it
  strips and refuses.

#### `pack` for a native plugin

A native plugin is a Linux program in Rust, C or another compiled language that links `libreeve.so.1`. Its manifest
names an `executable` where a .NET plugin has a `dllAssetName`. You build the program for each platform, put it into a
directory per platform together with the files it needs, and pack the directories:

```bash
reeve-plugindev pack \
    --build linux-x64=build/x64 --build linux-arm64=build/arm64 \
    [--manifest reeve-plugin.json] [--out reeve-plugin-pack] \
    (--key <pem> [--signed-by <label>] | --unsigned) [--version <semver>]
```

- The runtime identifiers are `linux-x64` and `linux-arm64`, once each; one of them is enough. `--manifest` defaults to
  `reeve-plugin.json` in the current directory. `--build` and `--project` exclude each other.
- The tool cannot read from a program what it declares, so the source manifest carries the `declared` section. `pack`
  checks it with the rules it applies to a .NET plugin. Every member must be there, `null` where it has no value; a
  refusal names the first one that is missing.
- `minSdkVersion` in the source manifest goes into each build as it is.
- It takes the files of each directory as they are, subdirectories included, and adds `reeve-native.json`, by which the
  host recognises and describes the build. Strip debug symbols yourself.
- `<out>` holds `<runtime identifier>/`, `reeve-plugin.json` and `layer.tar`, in which the executable has the execute
  bit. The options for signing, `--version` and `--out` work as for a .NET plugin, and a signature covers the same
  things with `runtimeIdentifier` in the place of `targetFramework`.

`pack` refuses a build when

- the executable is not at the top of the directory, not an ELF program for that platform, statically linked, linked for
  another C library than glibc, or does not need `libreeve.so.1`;
- the executable or a library in the directory needs a newer glibc than 2.43, the version of the host (Ubuntu 26.04).
  Build on a system with glibc 2.43 or older;
- it contains a `libreeve.so*`, because the host provides that library;
- it contains a symbolic link or a `reeve-native.json`;
- the layer with all platforms is 50 MiB or larger, the limit of the host;
- the manifest has a `deployment`: a native plugin cannot deploy workloads;
- `--out` lies in a build directory, or a build directory in `--out`, also through a symbolic link. The package would
  become a part of the next one. With `--build linux-x64=.` pass an `--out` outside the current directory;
- the file of `--key` lies in a build directory, because it would be published with the plugin.

A source manifest for a plugin with one configuration field and one workflow block:

```json
{
  "pluginTypeId": "acme-lamp",
  "displayName": "Acme Lamp",
  "version": "1.0.0",
  "executable": "acme-lamp",
  "minSdkVersion": "1.14.0",
  "permissions": ["http.outbound"],
  "hosts": ["*"],
  "declared": {
    "schemaVersion": 1,
    "factory": {
      "displayName": "Acme Lamp",
      "description": "Lamps of Acme on the local network.",
      "category": "Input",
      "configurationSchema": [
        { "name": "address", "label": "Address", "type": "Text", "required": true, "sensitive": false, "defaultValue": null, "description": "The address of the lamp.", "options": null }
      ],
      "discoveryMatchers": [],
      "requestedPermissions": ["http.outbound"],
      "requestedDeviceTypes": [],
      "requestedHosts": ["*"],
      "supportsConfigFlow": false
    },
    "parts": {
      "blocks": [
        {
          "blockTypeId": "acme.pulse",
          "displayName": "Pulse",
          "description": "Switches a lamp on for a time.",
          "category": "Devices",
          "inputs": [
            { "name": "Seconds", "displayName": "Seconds", "type": "Number", "isRequired": true, "allowedValues": null, "scopeVariables": [], "sensitive": false }
          ],
          "outputs": [],
          "configurationSchema": [],
          "isIdempotent": false,
          "isPrivileged": false,
          "source": null,
          "hasDynamicPorts": false,
          "supportsDeclaredOutputs": false,
          "declaredOutputsCollect": false,
          "typeParameters": [],
          "subCanvases": [],
          "onlyDrivesItsSubCanvases": false,
          "canSuspend": false,
          "portsAreResolvedElsewhere": false,
          "runsWorkflowFrom": null
        }
      ],
      "alertSubscribers": []
    }
  }
}
```

The manifest `pack` writes keeps these members, without `minSdkVersion`, and adds the builds:

```json
"builds": [
  {
    "runtimeIdentifier": "linux-arm64",
    "sha256": "<SHA-256 of the executable>",
    "minSdkVersion": "1.14.0",
    "manifestSha256": "<manifest digest, only when signed>",
    "signature": "<signature, only when signed>"
  },
  { "runtimeIdentifier": "linux-x64", "...": "..." }
]
```

An older Reeve that does not know native plugins refuses such a manifest as `invalid_build`.

#### `pack` for a plugin in Python

A plugin in Python is a native plugin whose manifest says in `python` which Python it needs. It has either `versions`, one
to eight versions in ascending order on which the plugin runs and on no other, or `minimum`, the first version it runs on:

```json
"executable": "python-plugin",
"python": { "versions": ["3.14", "3.15"] },
"minSdkVersion": "1.15.0",
```

```json
"python": { "minimum": "3.13" }
```

The directory of a platform holds the Python packages by the versions they fit:

| Directory | Holds |
| --- | --- |
| `packages/` | Packages that fit every version: pure Python and extension modules for the stable ABI (`*.abi3.so`) |
| `packages-cp314/`, `packages-cp315/` | Packages built for that one version, only with `versions` |

`pack` writes `python` into the `reeve-native.json` of each build, and the signature covers it as a part of the manifest.
In addition to the refusals for a native plugin, `pack` and `validate` refuse

- a `minSdkVersion` below 1.15.0, the first SDK whose hosts know `python`;
- a directory `packages-cp3N` for a version that `versions` does not list, and any such directory beside `minimum`;
- a listed version without its directory when another version has one. A plugin whose packages all fit every version needs
  none;
- a file `*.cpython-3N-*.so` outside `packages-cp3N`, so with `minimum` every such file. Use a build of the package for the
  stable ABI or in pure Python, or list the versions;
- an ELF file for another architecture below `packages` or `packages-cp3N`.

### `sign`: sign what `pack` wrote

```bash
reeve-plugindev sign [--pack reeve-plugin-pack] --key <pem> [--signed-by <label>]
```

- It signs the output of `pack --unsigned` in place and writes what a signed `pack` writes: `signature` and
  `manifestSha256` in each build, `signedBy`, and a new `layer.tar`. `--key` and `--signed-by` work as for `pack`.
- It builds, restores and loads nothing of the plugin. It reads the files of the output and hashes them.
- It refuses an output whose files are not exactly the ones in its `layer.tar`, whose entry file does not have the
  `sha256` of the manifest, or that holds a file `pack` does not write; only regular files are accepted, no links. It refuses a number or a
  repeated member name that a signed `pack` refuses.
- It refuses an output that is signed already. To sign with another key, pack again with `--unsigned`.
- A refusal exits with code 1 and leaves the output as it was.

#### Signing is not optional

`pack` refuses to run without `--key` unless `--unsigned` is passed, which it announces on stderr. It refuses `--key`
without a signer label (`--signed-by`, or a `signedBy` already in the manifest), and it refuses `--unsigned` together
with either. A release job therefore has to decide, and the recipe below decides in the open: it
fails a release in your own repository when the key is missing, and checks the manifest it got back. Without those
steps a release could go out unsigned, and every host that has verified the previous release raises
`signature_dropped` and asks for confirmation.

#### A release in two jobs

`pack` runs the build of the plugin, the build steps of its packages and the plugin's own code, so a key in the same job
is within reach of every dependency. Pack in a job without the key, pass the output on as an artifact, and
[sign](#sign-sign-what-pack-wrote) it in a second job that runs nothing of the plugin. Only the second job may write packages.
Whoever controls the first job still decides what gets signed; the key itself stays out of its reach.
The second job installs the tool by the tool manifest, `nuget.config` and `global.json` of the tagged commit, so whoever may
merge a change to these files chooses the tool that runs beside the key. The tool manifest must pin a version that has `sign`.

If the plugin has a sidecar, the image digest goes into a copy of the manifest before `pack`, because `pack` refuses a
manifest the backend's manifest parser refuses, and a `sha256:REPLACED_BY_CI` digest is one.

This is the shape of the workflow in the plugin template. The repository secret
`REEVE_PLUGIN_SIGNING_KEY` holds the ML-DSA-65 private key in PEM form, and the repository variable
`REEVE_PLUGIN_SIGNED_BY` holds the label of your trusted signing key. A third-party publisher sets its own label. The
`reeve` label belongs to the official key.

The first job builds, tests and packs, and uploads `pack-out`:

```bash
VERSION="${GITHUB_REF_NAME##*/}"; VERSION="${VERSION#v}"

# 1. Stamp what only the pipeline knows (a plugin with a sidecar; others skip this).
printf '%s' "$ADAPTER_IMAGE_DIGEST" | grep -Eq '^sha256:[0-9a-f]{64}$' && ! printf '%s' "$ADAPTER_IMAGE_DIGEST" | grep -Eq '^sha256:0+$' \
  || { echo "ERROR: '$ADAPTER_IMAGE_DIGEST' is not a real image digest"; exit 1; }
jq --arg d "$ADAPTER_IMAGE_DIGEST" '.deployment.workloads[0].image.digest=$d' \
   reeve-plugin.json > reeve-plugin.stamped.json

# 2. Pack.
reeve-plugindev pack --project src/MyPlugin/MyPlugin.csproj --manifest reeve-plugin.stamped.json \
    --out pack-out --version "$VERSION" --unsigned
```

The second job downloads `pack-out`, installs the tool and does the rest. A fork has no access to the secret:

```bash
VERSION="${GITHUB_REF_NAME##*/}"; VERSION="${VERSION#v}"

# 3. Sign, and assert what the host will look for.
if [ -n "${SIGNING_KEY:-}" ]; then
  : "${SIGNED_BY:?set the REEVE_PLUGIN_SIGNED_BY variable to the label of your trusted signing key}"
  KEY_FILE="$(mktemp)"; trap 'rm -f "$KEY_FILE"' EXIT
  printf '%s\n' "$SIGNING_KEY" > "$KEY_FILE"
  reeve-plugindev sign --pack pack-out --key "$KEY_FILE" --signed-by "$SIGNED_BY"
  jq -e --arg by "$SIGNED_BY" '(.builds | length > 0 and all(has("signature"))) and .signedBy == $by' \
    pack-out/reeve-plugin.json > /dev/null || { echo "ERROR: the packed manifest is not signed as $SIGNED_BY"; exit 1; }
elif [ "${ALLOW_UNSIGNED:-}" != "true" ]; then
  echo "ERROR: no signing key for release $GITHUB_REF_NAME"; exit 1
fi

# 4. Publish, in a step of its own that does not have the key.
cd pack-out
oras push "$IMAGE:$VERSION" \
    --config reeve-plugin.json:application/vnd.reeve.plugin.config.v1+json \
    layer.tar:application/vnd.reeve.plugin.layer.v1.tar
```

Nothing edits the manifest after `sign`. The size check against the 50 MB extraction cap is
inside `pack` and `sign`. Plugins without a sidecar skip step 1 and pass `--manifest reeve-plugin.json`. A repository
with several plugins packs each into a directory of its own and signs each directory. Set
`include-hidden-files: true` on the upload, because a build may hold hidden files and `sign` refuses an output that lacks one.

`PluginBuildDigest` in `Reeve.PluginPackaging` holds the rule of the build's listing. `Files` returns the regular files
of a build directory in the listing's order, without the two top-level files the host writes and refusing links and
ambiguous paths. `DigestOf` takes the lowercase-hex SHA-256 and the relative path of each file in that order and returns
the digest, so a host that already has the hashes computes it without hashing again, and `IsEntryOnly` tells whether the
files are the entry alone. `Compute` hashes the files `Files` returns and digests them with `DigestOf`.

`PluginSignatureVerifier` in `Reeve.PluginPackaging` verifies what `pack` writes: `VerifyBuild(publicKeyBase64,
digest, manifestJson, targetFramework, signatureBase64)` takes the digest `PluginBuildDigest.Compute` returns for the
build's directory, the decoded text of `reeve-plugin.json` (without a byte order mark, which is refused as invalid
JSON) and the `targetFramework` of the build the signature belongs to. `VerifySingleFile` takes the lowercase-hex
SHA-256 of a single-file artefact (`<plugin.dll>`) and the manifest. Its payload is
`reeve-file-v2:<hex>:<manifest digest>`, a prefix of its own, so a build signature never verifies as a single-file one.
Its manifest digest covers every top-level member except `signature` and `manifestSha256`. `pack` writes no flat
manifest, so the publisher of a single-file artefact computes `PluginManifestDigest.Compute(manifestJson)`, signs the
payload, and writes the digest as the top-level `manifestSha256` and the signature as `signature`. The verifier
recomputes the manifest digest with `PluginManifestDigest.Compute`. A manifest that hashes to another digest than its
`manifestSha256` comes back as `ManifestMismatch`, and a manifest that cannot be canonicalised, or that has no build
with that `targetFramework`, as `InvalidManifest`. A malformed key or signature, and a platform without ML-DSA, come
back as a status and a message, not as an exception. A directory that holds a `.pdb` has a digest that never
verifies, because the host does not extract debug symbols.

## Output streams

Standard output carries what a caller reads as the result of a command: the JSON verdict of `validate`, whether it is
`{"status":"ok"}` or a rejection; the report of `deploy validate`, `PASS` or `FAIL` with its problems; the rendered
artifacts of `deploy render`; the report of `observe replay`, a failing verdict included; and the usage that a help
request prints. `watch` and `test` pass the standard output of the `dotnet` processes they start through to standard
output.

Standard error carries the tool's own messages: every log line (information, warning, failure), a refusal or failure
text such as a missing file or argument, an unknown subcommand, and the unexpected error with its stack trace. `watch`
and `test` pass the standard error of those `dotnet` processes through to standard error. The tool's own messages are
written synchronously, so they are complete when the process exits.

A help request is `--help`, `-h` or `help` as the only argument after a known command, or after the first argument of
`deploy` and `observe`. It prints the command's usage to standard output and exits 0: a command with a usage of its own
prints that, any other prints the tool's. An unknown command is refused with exit 2 whatever follows it.

## Exit codes

| Code | Meaning |
| --- | --- |
| 0 | Success |
| 1 | An unexpected error (written with its stack trace); a missing required flag (one line and the usage, no stack trace); a `pack`, `sign` or `declare` refusal, a `pack` project, manifest or key file that does not exist included; a `validate` manifest that cannot be parsed; or a `deploy validate` or `deploy render` manifest that does not exist, cannot be read or is invalid |
| 2 | No subcommand or an unknown one; a `watch` project directory, a `test` project's `tests` folder, a `validate` manifest, DLL or build directory, or a `declare` manifest that does not exist; a `--build` of `validate` that is not usable; `test` for a native plugin without a `Cargo.toml`; a missing `deploy` manifest argument or `deploy render` provider, or an unknown provider; or an `observe replay` that was refused its usage or could not certify anything |
| 3 | Pre-flight validation rejected the candidate (`validate`), or an `observe replay` verdict of failure |

## Auth header for protected backends

When the target backend requires authentication, which is the default, pass `--auth-header "Bearer <token>"`. The
token must be a session token or a personal access token whose scope includes `integrations.manage` (see
[API authentication](https://github.com/reeve-iot/reeve/blob/main/docs/architecture/security/authentication.md)).

## Trust model

The tool is an HTTP client of the host's existing reload endpoint. It never calls into the host's plugin instance
manager directly and never bypasses authentication. A plugin reloaded by `reeve-plugindev watch` goes through the same
pipeline as one reloaded by an admin clicking the button: the host judges the target (version floor, manifest and the
pool's verification of the build), drain capture (if the running instance implements `IPluginDrainable`), stop, start
of the new build in the pool, and restore (if drained).

Some commands run the plugin's own code in the tool's process, with the permissions of the user who runs them: `declare`
and `pack` load each build to describe it (its registration, the factory's properties and the static constructors they
reach), `validate` does so unless `--metadata-only` is given, and `test` and `observe replay` run the plugin's tests and
the plugin itself. `deploy` runs none, and `watch` runs none itself but builds the project, and a build can run any step
the project defines. Run `declare`, `pack` and the default `validate` only on source you trust, in a disposable
environment such as a CI job when the source is a third party's, and use `validate --metadata-only` to inspect an
artifact without running it. `sign` runs none of the plugin's code.
