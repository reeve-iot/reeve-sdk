# Constraints

The rules the SDK keeps so that a plugin built against one release loads and runs against every later release of the
same major version. The build enforces the rules it can; the rest is for review.

## The plugin reference set

A plugin references only the plugin-abstractions package, the contracts package, the plugin-authoring helpers, the
shared adapter wire-protocol contracts and NuGet packages, never the host's application, infrastructure, domain or
API-contracts assemblies. `Reeve.PluginAbstractions`, `Reeve.Contracts`, `Reeve.Adapters.Protocol` and
`ReeveWorkflow.Abstractions` are the assemblies shared with a plugin's load context (the list is
`src/Reeve.PluginPackaging/HostSharedAssemblies.txt`). Anything else a plugin ships loads isolated, and a shared type
whose identity splits fails with a missing-method error at first use.

A project that a plugin, or a plugin's test project, references sets `ReevePluginFacing=true`. `REEVE0101` fails its
build when a `Reeve.Workloads.*` package, `Reeve.PluginDeployment` or `Reeve.PluginObservation` is anywhere in its
reference closure, so a plugin never receives a Workloads dependency through the SDK. The projects that carry one set
`ReeveSdkWorkloads=true`: `Reeve.PluginDeployment`, `Reeve.PluginObservation` and the `Reeve.PluginDev` tool.

Three libraries hold what the host and the tool must agree on:

- `Reeve.PluginPackaging` holds the packaging contract that `pack` writes and the host reads: the `declared` section
  model with its reader and rules, the files of a build and its digest, the builds reader, the target-framework reader,
  `SemVer`, the plugin type-id rule, the build selector and the strict manifest reader. `pack`, `validate` and the
  install run the manifest checks through the same code. The `deployment` section is judged by the
  `PluginDeploymentRule` of `Reeve.PluginDeployment`, which the caller passes to the reader as a delegate, because the
  reader is AOT-compatible and takes no Workloads dependency. A refusal is a `PluginManifestException` with a reason
  code.
- `Reeve.PluginDeployment` holds what a sidecar's deployment section and Reeve extension mean: the extension validator
  and model, the variables and credential a sidecar receives, the gateway route, the shipped provider descriptors, the
  deployment rule of the manifest reader and the published `deployment.schema.json`.
- `Reeve.PluginObservation` holds what a plugin's observer must satisfy: the rule that decides which frame kinds
  replicate (`ObservedFrameRule`, which the host's observation engine calls too, so the replay and the engine cannot
  disagree about it) and the in-memory simulation of an owner and a follower that `reeve-plugindev observe replay`
  runs. Its public surface is `ObservationReplay` with its report and exception, the frame rule and the frame routing.
  The host's replication transport is a contract between host replicas, not between a plugin and the host, and the
  simulation does not cover it.

## The SDK floor

A plugin names the SDK it needs, never an application version. The committed manifest carries `minSdkVersion`, the
lowest SDK version the plugin runs on, and `pack` writes `minSdkVersion` in every build of the released manifest: the
higher of the committed value and the version of `Reeve.PluginAbstractions` in the build's `deps.json`. Whatever a
plugin can depend on is in the SDK contract, the manifest vocabulary included, so a manifest field the host starts to
accept is an SDK minor release.

A build with floor `M` runs on a host that provides SDK `H` when `H.Major == M.Major` and `H >= M`.
`SdkCompatibility.Judge(provided, floor)` in `Reeve.PluginPackaging` decides it, and the host calls it at install and at
load. The assembly version of every SDK assembly is `{major}.0.0.0`, so the runtime binder never refuses a plugin
inside one major version and this rule is the only place compatibility is decided. A build the host refuses carries one
of three reason codes:

| Code | When | Message |
| --- | --- | --- |
| `sdk_too_old` | `H < M` in the same major | This plugin needs Reeve SDK {M} or newer in the {M.Major}.x line; this Reeve provides SDK {H}. Upgrade Reeve to a release that provides SDK {M}. |
| `sdk_major_mismatch` | the majors differ | This plugin was built for Reeve SDK {M.Major}.x; this Reeve provides SDK {H.Major}.x. Install a release of the plugin built for SDK {H.Major}.x. When `M.Major > H.Major` the last sentence is "Upgrade Reeve to a release that provides SDK {M.Major}.x." |
| `sdk_floor_missing` | the build declares no `minSdkVersion` | This plugin was built before the Reeve SDK split and declares no minSdkVersion. Rebuild it against Reeve SDK {H}, the release this Reeve provides. |

A host that is configured to warn instead of refuse may load a build that is `sdk_too_old` only
(`SdkCompatibilityVerdict.IsWarnable`). A major mismatch and a missing floor are always refused, because the members a
plugin binds may not exist. `UpgradingReeveCures` tells the host whether upgrading Reeve resolves a refusal: it does for
`sdk_too_old` and for a major mismatch whose floor major is above the host's, and it does not for a host in a newer
major than the plugin.

A build with no `minSdkVersion` is pre-split whatever else it declares (`minBackendVersion`, a `compatibility` block or
nothing), and the manifest reader reads it as a build without a floor so the host refuses it with `sdk_floor_missing`.
A plugin carries no application version range: a manifest that declares `minSdkVersion` beside `minBackendVersion` or a
`compatibility` block is refused as invalid, and `pack` refuses both names and the block. Wherever a check judges the
floor and something else, it judges the floor first: `PluginBuildSelector` before the target framework, `validate`
before the framework and the shared assembly versions. The selector takes the SDK version the host provides and never
selects a build without judging its floor.

The application-version floors of widgets and blueprints are the host's own and are not read through this SDK.
`CompatibilityRange` stays as a plain version range.

The build signature covers the files of each build directory and the manifest (`reeve-build-v2:<build digest>:<manifest
digest>`, see `docs/plugin-dev-cli.md`), including the build's own `minSdkVersion`, so the floor is signed. The signed
`deps.json` still bounds the floor from below: `pack` writes at least the
`Reeve.PluginAbstractions` version it names, in the same major. `SdkCompatibility.JudgeFloorBound(floor, builtAgainst)`
checks that bound, returns `sdk_floor_below_build` when it does not hold, and `validate` calls it on a built manifest
whose `deps.json` sits beside the DLL. A host calls it after it has verified the signature.

## SDK projects grant their internals to nobody

A project under `src/` has no `InternalsVisibleTo`: not to the host, not to a test assembly. Whatever the host or a test
needs from an SDK project is public API a plugin author could use, or it lives in the host or the test. `REEVE0102`
fails the build of such a project that grants `InternalsVisibleTo` through an `InternalsVisibleTo` item, an
`AssemblyAttribute` item or a source file that mentions the attribute. `Reeve.PluginDev` is an executable tool that
only its test projects reference, so the types they use are public. A type that only tests would use is internal, and
its tests reach the behaviour through the public entry points.

## Plugin contracts are append-only

A built plugin binds to the exact signatures it was compiled against. Never widen a compiled contract by appending to a
positional record's primary constructor: it breaks every built plugin with a `MissingMethodException`. Add init-only
properties, and add a new facade query as a default-implemented member rather than a new sub-facade. The canonical
device records in `Reeve.Contracts` follow the same rule: a plugin constructs them, directly or through the
`Reeve.PluginAuthoring` builders, so a new member of an existing record is an init-only property and only a new record gets a new primary
constructor.

No REST DTO is on the plugin ABI. Every member a plugin can reach on `Reeve.PluginAbstractions` takes and returns the
canonical device model, SDK-owned records, types of `ReeveWorkflow.Abstractions`, the runtime and the
`Microsoft.Extensions` abstractions the library already depends on, never a type the host declares for its REST or SPA
surface. The records the facades `IDeviceReadAccess`, `IDeviceControlAccess`, `ISceneService`, `IWorkflowService`,
`IDeviceService` and `IScriptHostServices` take and return live in `Reeve.Contracts` (`Reeve.Contracts.Devices`,
`.Scenes`, `.Household` and `.Automations`). They are sealed records whose members are `required init` properties and
carry what a plugin needs, not what the SPA renders. They grow by optional `init` properties only, never by a new
`required` member, so a plugin or a test that constructs one keeps compiling and loading. The records a plugin builds as
input (`NewWorkflow`, `WorkflowUpdate`, `WorkflowImport` and `DeviceHistoryFilter`) keep optional members optional.
`PluginAbstractionsSurfaceTests` in `tests/Reeve.Contracts.Tests` walks every public and protected member of
`Reeve.PluginAbstractions`, recursively through SDK-declared types, and fails with the member and the type when one
reaches an assembly outside its allowlist.

Every published library tracks its public API with `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt`, checked by
`Microsoft.CodeAnalysis.PublicApiAnalyzers` with `RS0016`, `RS0017`, `RS0022`, `RS0024`, `RS0025`, `RS0026`, `RS0027`,
`RS0036`, `RS0037` and `RS0041` as errors. The generated JSON serializer contexts `AdapterProtocolJsonContext` and
`PluginDeclarationJsonContext` are the only types exempt from `RS0041`, because generated code is not nullable-annotated. A new public member must be listed in `PublicAPI.Unshipped.txt`, and the release commit
moves the file's lines into `PublicAPI.Shipped.txt`. Removing or changing a shipped member is a change of the major
version. Package validation compares each package against the previous release (see Releases below).

The secret sealing of `Reeve.Adapters.Protocol` is behaviour a built plugin relies on, not only a signature. A plugin
seals with the copy of `Reeve.Adapters.Protocol` the host shares with it, while its adapter opens with the copy the
adapter was built against, so a host on a later SDK seals to adapters of earlier SDKs. `AdapterSecretEncryptor.Encrypt`
therefore seals to every key format an adapter of the same major version publishes, the X25519 key of SDK 1.8 and
earlier as well as the X-Wing key, and drops a format only in a major release.

## Canonical device contracts are append-only

Canonical records grow by addition only. The capability-kind enumeration is stored by numeric ordinal in descriptors and
scene actions, so never insert, reorder or reuse a member. A retired ordinal stays reserved. Never add a write-only
capability key with nowhere to route.

The same holds for every enum stored by ordinal (`CapabilityKind`, `DeviceType` and others). Storage stays numeric even
where the HTTP surface uses strings. Reads accept both forms and refuse an undefined value, and an ordinal a build does
not know is skipped so the rest of the device stays usable. Where no safe default exists the producer chooses
explicitly: a cover position is required, and `null` means unknown, never `0` as closed.

A channel list (`outlet.channels`) is one catalogued capability of kind Channel, and the members of each channel are
catalogued separately in `CanonicalChannelMembers`, keyed `<root>.channels[].<member>`. A member has the kind, unit and
range its entry lists: `isOn` is a Toggle, `brightness` a Number. `CanonicalPropertyKey.TryParseMember` parses a
channel-member key and refuses a member the catalog does not list for that root; `CanonicalPropertyKey.TryParse` accepts
`isOn` only. A channel's `ChannelDeclaration.Members` is the complete list of the channel's members, `isOn` included, each
with its own controllability, range and tokens. A null list means the channel has exactly `isOn`, governed by the channel's
`Controllable`. With a list, `isOn` exists only when it is listed, its entry's `Controllable` equals the channel's, and a
channel with no `isOn` entry is not controllable. Duplicate members and members the catalog does not list are refused by
`CapabilityAvailabilityBuilder`. A discovered switch or outlet channel always has `isOn` (its state key) and never lists it as
a member; a discovered appliance channel has `isOn` only as a member. `DiscoveredSwitchChannel.ToChannelDeclaration` and
`DiscoveredApplianceChannel.ToChannelDeclaration` apply this. A channel record grows by an init property, which the codegen
adds to the catalog; a composite property of a channel record (the per-channel power of an outlet) has no channel-member key
and stays out of the catalog.

`tests/Reeve.Contracts.Tests` guards this: the capability-kind ordinals, the primary-constructor signature of every
canonical record and of the records plugins construct, and the shape of `DeviceEventPayload.EventId`.
`CanonicalCapabilityCatalog.g.cs` is generated from the canonical records and checked by `contracts-codegen check`.
The generated files under `native/` are checked by `native-codegen check`.

## Releases

All packages are released together at the `<Version>` in `Directory.Build.props`, the SemVer version of the SDK. A
release takes its version from the tag without the `v`, and the release commit raises `<Version>`, moves
`PublicAPI.Unshipped.txt` into `PublicAPI.Shipped.txt` in every published library and sets the template pins. A
stable version is published once; to correct a bad release, publish the next version. The stamp committed in
`Directory.Build.props` is a release version, never a prerelease.

- `AssemblyVersion` of every SDK assembly (every project that sets `ReeveSdkProject` or `ReevePublishedLibrary`) is
  `{major}.0.0.0`, derived from the project's `<Version>`. A plugin's reference to a
  shared SDK assembly therefore binds to every release of the same major version, and a new major version changes the
  identity of the assemblies. `FileVersion` is the numeric core of `<Version>` with a trailing `.0`, and
  `InformationalVersion` is `<Version>` as written.
- Every published library sets `EnablePackageValidation`. When `PackageValidationBaselineVersion` is set it is
  the last release on nuget.org, and package validation fails the pack of a later package that breaks the API of the baseline.
- The packages that depend on `Reeve.Workloads.*` and `ReeveWorkflow.Abstractions` take them as ranges bounded below by
  the version the SDK builds against, so a plugin repository can move `Reeve.Workloads.*` within the major version without
  a new SDK release. The range ends before the first major version the SDK is not known to work with: 2.0.0 for
  `Reeve.Workloads.*` and 3.0.0 for `ReeveWorkflow.Abstractions`. `ReeveWorkflow.Abstractions` is shared with
  the plugin's load context, and a plugin built against a later minor version loads only in a host and a
  `reeve-plugindev` tool that carry that version or a later one. The tool ships the lower bound, so the plugin template
  pins the lower bound, and a plugin that needs a later version waits for an SDK release that raises it.
- Raising the lower bound of a library to a version that is not additive is a major release of the SDK. Raising only the
  upper bound, so that a host may bring the next major version of a library, is a minor release: the SDK still builds
  against the lower bound and names nothing that the next major version removed.

## What the build enforces

| Code | Rule |
|---|---|
| `REEVE0101` | A plugin-facing project has no Workloads dependency in its closure |
| `REEVE0102` | A project under `src/` grants `InternalsVisibleTo` to nobody |
| `REEVE0103` | C# source carries no comments other than documentation comments on externally visible declarations |
| `RS00xx` | The public API of a published library matches `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` |
| `CA2007` | A published library awaits with `ConfigureAwait(false)`; a warning locally, an error in CI |
| `IL2026` and the AOT set | An AOT-compatible project has no trimming or reflection hazard |

CI builds with `ContinuousIntegrationBuild`, which turns every warning into an error except the NuGet vulnerability audit warnings (NU1901 to NU1904), so a warning (CA2007, or CS8032 when
a compiler skips an analyzer) fails the build. `REEVE0103` reports `//` and `/* */` comments wherever they stand,
including after a directive. It allows preprocessor and pragma directives, generated files and documentation comments
(`///` and `/** */`) on a type or member that is public or protected, nested ones included, and on an explicit interface implementation inside such a type; a documentation comment inside
a body or on a private or internal declaration is reported. The analyzer is compiled against Microsoft.CodeAnalysis 4.8 so
that every compiler of the .NET 11 SDK loads it, and Renovate leaves that reference alone. A vendored file that keeps a licence header is exempted with an `.editorconfig` section for its path that sets
`dotnet_diagnostic.REEVE0103.severity = none`. Comments in TypeScript sources are not checked by
the build; the rule is kept in review.
