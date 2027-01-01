# Changelog

All notable changes to the Reeve SDK are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses
[Semantic Versioning](https://semver.org/spec/v2.0.0.html). Removing or renaming a public member is a major
change.

## Unreleased

## 1.20.0 - 2027-01-01

### Added

- The npm package `@reeve-iot/widget-sdk`: the TypeScript types of the API that a custom widget gets in `window.reeve`
  when its manifest declares `minSdkVersion`, and in `@reeve-iot/widget-sdk/testing` a mock of that API for the tests of
  the widget.

## 1.19.0 - 2027-01-01

### Changed

- The SDK packages accept `ReeveWorkflow.Abstractions` 4.x as well as 1.x, 2.x and 3.x. They still build against 1.3.1. 4.0.0
  only adds to that package: the record `WorkflowExpressionReads` and the method `IWorkflowBlockExpressions.ReadsOf`, which
  returns it and has a default implementation. A plugin that loads in a host with 3.x therefore loads in one with 4.x.

## 1.18.0 - 2026-12-29

### Added

- `reeve-plugindev sign` signs the output of `pack --unsigned` without building or loading the plugin, so that the signing
  key can stay in a job that runs none of the plugin's code. The workflows of the plugin templates pack and sign in two jobs.

### Changed

- The SDK packages accept `ReeveWorkflow.Abstractions` 3.x as well as 1.x and 2.x. They still build against 1.3.1. 3.0.0 changes
  nothing in that package since 2.1.1, so a plugin that loads in a host with 2.x loads in one with 3.x.

## 1.17.2 - 2026-12-28

### Added

- A plugin that implements `IInstanceRemovalHandler` is told when an operator deletes its instance, so that it can release
  what it registered outside Reeve. `OnInstanceRemovingAsync` runs on the running instance right before it is stopped,
  for at most 15 s, and `DescribeInstanceRemoval` supplies a sentence for the delete dialog. A native plugin has no
  counterpart yet.
- `PluginHarness.RemoveInstanceAsync` in the TestKit ends a started plugin the way the host does when its instance is deleted.

## 1.17.1 - 2026-12-27

### Fixed

- `scenecontroller.lastUsedDial` carries the unit `index`.

## 1.17.0 - 2026-12-27

### Added

- The device event `dial.rotated` (`DeviceEventTypeTokens.DialRotated`) reports that a dial or scroll wheel of a remote
  was turned, and is sent while it turns. `DeviceEventPayload.Steps` has the detents since the previous event of that dial,
  positive clockwise; `ButtonIndex` says which dial. A dial is a channel of a scene controller with `dial.rotated` in its
  `AvailableEventTypes`, and may list button events for its push.
- The read-only property `scenecontroller.lastUsedDial` (`SceneControllerDevice.LastUsedDial` and
  `DiscoveredSceneControllerDevice.LastUsedDial`): the dial last turned or pressed, counted from 1 among the dials of the
  remote in the order of its channels. A remote may change its selected dial without reporting it.

## 1.16.0 - 2026-12-26

### Added

- `native/devices.md` lists the keys of an `input.command`, such as `light.brightness`, for every type of device, with the kind,
  the words and the limits of each value. It is in `reeve-native-<version>.tar.gz` too.
- `samples/native-cpp`, a complete plugin in C++20 with its build and its tests. The guide for native plugins says how a program in C++
  brings its C++ library.

### Fixed

- `ruff` and `pyright` in a plugin that `reeve-python new` made pass over what `reeve-python build` and `reeve-plugindev pack` wrote. For a
  plugin made earlier add `exclude = ["**/.*", "**/__pycache__", "**/node_modules", "build", "reeve-plugin-pack"]` to
  `[tool.pyright]` and `extend-exclude = ["build/**", "reeve-plugin-pack/**"]` to `[tool.ruff]`.

## 1.15.0 - 2026-12-25

### Added

- Plugins can be written in Python: `languages/python` has the package `reeve` for asyncio, the program that starts a plugin
  with the Python of its pool, and an example. Its module `reeve.polling` keeps the devices of a plugin that polls up to
  date, `reeve.flows` makes the steps and answers of config, repair and action flows, and `reeve.testing` runs a plugin
  in a test without a pool.
- The package `reeve-plugin-dev` with the command `reeve-python`. `reeve-python new` makes a plugin in Python with tests and a
  GitHub workflow that checks, packs and publishes it. `reeve-python build` builds one for `linux-x64` and `linux-arm64` from
  its `uv.lock`, without the debug information of compiled packages. `THIRD-PARTY-NOTICES.txt` in a build has the licences
  of the packages, the libraries that a package lists in `dist-info/sboms`, and texts the plugin adds with
  `[tool.reeve.notices]`.
- A release carries the wheels of `reeve-plugin` and `reeve-plugin-dev`, and `reeve-python-<version>.tar.gz` with the program
  that starts a Python plugin for both platforms.
- The manifest of a native plugin and `reeve-native.json` can say which Python the plugin needs, in the member `python`:
  either `versions`, a list such as `["3.14", "3.15"]`, or `minimum`, a version such as `"3.13"` that includes every later
  one. `PythonRequirement` in `Reeve.PluginPackaging` reads it.
- `reeve-plugindev pack` writes `python` into `reeve-native.json`. For a manifest with that member `pack` and `validate`
  require a `minSdkVersion` of at least 1.15.0 and check the Python packages of each build: `packages` for those that fit
  every version, `packages-cp314` and its kind for those built for one. `PythonBuildCheck` in `Reeve.PluginPackaging` has
  the rules.

## 1.14.1 - 2026-12-23

1.14.0 was not published completely; use 1.14.1.

### Added

- The contract for native plugins, written in Rust, C or another language with a C interface: the header
  `native/include/reeve.h` with the functions of `libreeve.so.1`, and the package `Reeve.PluginNative` with every operation
  that the host and a plugin ask of each other and the records they carry as JSON. A plugin in .NET is not affected.
- `native/README.md`, the guide for authors of native plugins with a complete example in C; `native/operations.json`, every
  operation with JSON schemas for code generators; and `native/build-stub.sh`, which builds the library that a native
  plugin links against for `linux-x64` and `linux-arm64`.
- Plugins can be written in Rust with the crate `reeve-plugin` in `languages/rust`: typed operations and records, builders
  for blocks and flows, an HTTP client for the egress proxy and the certificates of the home, and a test harness that runs
  a plugin without a host, a plugin in C too. The crate is on crates.io. A release carries the archive
  `reeve-native-<version>.tar.gz` with the header, the guide and the library to link against for `linux-x64` and
  `linux-arm64`.
- `samples/native-c`, a complete native plugin in C with its manifest, and `languages/rust/example`, one in Rust.
- Plugins that are native programs for Linux can be packed. Their manifest names an `executable` instead of a
  `dllAssetName` and has one build per `runtimeIdentifier` (`linux-x64`, `linux-arm64`) instead of one per
  `targetFramework`; signature, digest and layer are those of a .NET plugin. The author writes the `declared` section. A
  Reeve release that does not support native plugins refuses such a manifest as invalid.
- `reeve-plugindev pack` and `validate` take `--build <runtime identifier>=<directory>`, once per platform, for a native
  plugin. They check that the executable is a glibc program for that platform that needs `libreeve.so.1`, that neither it
  nor a library beside it needs a newer glibc than the 2.43 of the host, and that a packed build describes the plugin of
  its manifest. `pack` refuses an output directory or a signing key inside a build. `test` runs `cargo test` for a native
  plugin in Rust; `deploy` and `declare` refuse a native plugin with the reason.
- `Reeve.PluginPackaging`: `PluginManifestDocument.Executable` and `EntryFileName`,
  `PluginBuildDeclaration.RuntimeIdentifier` and `Target`, `PluginRuntimeIdentifiers`, an overload of
  `PluginBuildSelector.Select` that takes the host's runtime identifier, `NativeBuildCheck` for the files of a native
  build, and `NativePluginFile` for `reeve-native.json`, the file by which a host recognises one.

### Changed

- The SDK packages accept `ReeveWorkflow.Abstractions` 2.x as well as 1.x. They still build against 1.3.1, the version the
  Block template pins and the `reeve-plugindev` tool ships, so a plugin changes nothing. A plugin that uses a type
  ReeveWorkflow 2.0 removed, such as `ISubCanvasExecutor`, still builds, but a host that brings 2.x refuses to load it and
  names the type.
- A `declared` section that lacks a member is refused with the path of that member.
- `reeve-plugindev pack` refuses a .NET plugin whose build contains a `reeve-native.json`.

### Security

- `Reeve.PluginDeployment` requires YamlDotNet 18.1.2, which fixes GHSA-r5w3-c3gf-w53h. The Kubernetes client brings 18.1.0.

## 1.13.0 - 2026-12-22

### Added

- `WorkloadSessionOptions.ConnectTimeout` (`Reeve.Adapters.Protocol`) and `connectTimeoutMs`
  (`@reeve-iot/workload-client`) limit one connect attempt to the gateway, 5 seconds by default.
- The device event `camera.listening` (`DeviceEventTypeTokens.CameraListening`) reports that a sound source hears a
  camera. The source sends it every `CameraListeningReporting.RepeatEvery` (5 seconds) while audio really arrives, once
  per sound going on now with `SoundClass`, or once without it; after `CameraListeningReporting.StaleAfter` (20 seconds)
  without it nobody hears the camera. The host never publishes or stores it. The baby monitor shows a camera whose source
  does not send it as "nobody hears".

### Changed

- When `INotificationSink.SendNotificationAsync` throws, the host retries the sink for up to 24 hours, for a workflow
  notification too; the throw no longer fails the workflow block that sent it.
- The documentation of `IPluginDistributedCache` says that an entry may be gone at any time, before its TTL too, for
  example after a failure of the host's database. A plugin must be able to fetch or compute the value again; what must
  last goes into the settings store or object storage.

### Removed

- The plugin trigger types and the location feed are removed, in a minor version because a host refuses a plugin built
  for another major version. `ITriggerPlugin`, `ITriggerPluginFactory`, `ITriggerPluginRegistration`,
  `IUserLocationFeed`, `UserLocationSnapshot`, `GeofenceEvent` and `GeofenceEventType` are gone from
  `Reeve.PluginAbstractions`. `TriggerTypeDescriptor`, `TriggerPayloadFieldDescriptor`,
  `PluginFactoryScan.TriggerFactories` and `PluginDeclarationRules.MaxTriggers` are gone from `Reeve.PluginPackaging`,
  and `PluginPartsDescriptor` lost `Triggers` (its constructor and `Deconstruct` change). A plugin that implements a
  trigger drops it before it moves to this version. A manifest whose `declared` section carries a `triggers` list is
  still read, and the list is ignored. A host on SDK 1.12 or earlier refuses a manifest packed by this version of
  `reeve-plugindev`, so pack with the tool of the SDK version the plugin is built against.
- `dotnet new reeve-plugin` no longer has the `Trigger` kind.

### Fixed

- An adapter notices a gateway that no longer answers. Both session clients give a connect attempt up at its limit and
  drop a session that receives no frame for twice the negotiated heartbeat interval, at least 60 seconds, then reconnect
  with the existing backoff. Before, a connect to an unreachable node waited for the operating system's TCP timeout. The
  observer reports both, as a failed connect and as a faulted session. Rebuild the adapter with this release to get it.

## 1.12.0 - 2026-12-21

### Removed

- WASM plugin support (WIT, the Go, Python and Rust SDKs and the WASM types and manifest fields) is removed. Nothing
  uses these members, so this release removes public API in a minor version as an exception. A consumer changes:
  `WasmPluginDescriptor`, `WasmBlockDescriptor`, `WasmPluginKind`, `PluginLoaderKind.Wasm`, `PluginWasmAbi` and
  `PluginManifestReasons.UnsupportedAbi` are gone; `PluginManifestDocument` lost `Loader`, `ModuleAssetName` and
  `AbiVersion` (its constructor and `Deconstruct` change); `ManifestDeclarationReader.Read` lost its `native`
  parameter. The manifest reader no longer reads `loader`, `moduleAssetName` or `abiVersion`.

## 1.11.0 - 2026-12-20

### Added

- The `EvCharger` device type (`DeviceType.EvCharger = 24`, `EvChargerDevice`, `DiscoveredEvChargerDevice`) models an
  electric vehicle charger. `evcharger.state` takes the charger's own states (`EvChargerStateTokens`:
  `not_plugged_in`, `plugged_in_no_demand`, `plugged_in_demand`, `plugged_in_charging`, `plugged_in_discharging`,
  `session_ending`, `fault`). The other members are `chargingEnabled`, `maximumChargeCurrent`, `circuitCapacity`,
  `sessionEnergy`, `sessionDuration`, `power`, `energy`, `mode`, `fault` and `stateOfCharge`.
- `ApplianceDevice.Channels` and `DiscoveredApplianceDevice.Channels` describe the compartments or cooking zones of an
  appliance, one `ApplianceChannel` / `DiscoveredApplianceChannel` each, with `targetTemperature`, `currentTemperature`,
  `temperatureLevel` and `isOn`. A discovered channel declares each of them as a member with its own range.
- `CameraDevice` gains `Light` and `LightBrightness`, and `DiscoveredCameraDevice` gains `Light`, `LightBrightness` and
  `AvailableEventTypes`, so a camera can declare that it raises `camera.doorbellPressed`.
- Channel members other than `isOn` are catalogued and addressable. `CanonicalChannelMembers` lists the members of each channel
  of a device type with their kind, unit and range (`switch`, `outlet` and `appliance` channels), and
  `CanonicalPropertyKey.TryParseMember` parses `<root>.channels[<n>].<member>` for a member the catalog lists. `TryParse` is
  unchanged and accepts `isOn` only. `ChannelDeclaration.Members` (`ChannelMemberDeclaration`) declares the controllability,
  range and tokens of each member per channel, and `DiscoveredChannelMember` does the same on the discovered side
  (`DiscoveredSwitchChannel.Members`, `DiscoveredApplianceChannel.Members`). A channel without members has exactly `isOn`; with members, the list is complete and `isOn` is a member only when listed.
- `OutletChannel.Brightness` carries the dimming level of an outlet channel.
- `MediaPlayerDevice.IsOn` and `DiscoveredMediaPlayerDevice.IsOn` switch a media player on and off (`mediaplayer.isOn`).
- `WaterHeaterDevice` and `DiscoveredWaterHeaterDevice` gain `Boost` and `BoostDuration`.

### Changed

- The WIT package is `reeve:plugin@1.0.3`; `deviceKind` lists `evCharger`.

## 1.10.0 - 2026-12-20

### Added

- The `AirPurifier` device type (`DeviceType.AirPurifier = 23`, `AirPurifierDevice`, `DiscoveredAirPurifierDevice`)
  models a fan that reports the air it measures and the condition of its filters. It carries the fan members of
  `FanDevice` (`airpurifier.isOn`, `fanMode`, `oscillating`, `percent`, `presetMode`, `direction`), the readings of
  `SensorDevice` (`temperature`, `humidity`, `co2`, `voc`, `pm1`, `pm25`, `pm10`, `formaldehyde`, `airQualityIndex`),
  `airpurifier.airQuality` (`AirQualityTokens`), the life and change indication of the HEPA and the activated-carbon
  filter (`hepaFilterLife`, `carbonFilterLife`, `hepaFilterChange`, `carbonFilterChange`, with
  `FilterChangeIndicationTokens`) and `airpurifier.command`, which takes `reset_hepa_filter` and `reset_carbon_filter`
  (`AirPurifierCommandTokens`).

### Changed

- The WIT package is `reeve:plugin@1.0.2`; `deviceKind` lists `airPurifier`.

## 1.9.0 - 2026-12-15

### Security

- `AdapterSecretEncryptor` (`Reeve.Adapters.Protocol`) creates X-Wing key pairs, the hybrid post-quantum KEM that
  combines ML-KEM-768 with X25519, instead of X25519 key pairs, and seals to an X-Wing key as the X-Wing ciphertext, a
  nonce and the ChaCha20-Poly1305 ciphertext. An adapter's public key grows from 64 to 2432 hex characters and a sealed
  32-character secret from 184 to 2360. `Encrypt` still seals to the 32-byte X25519 key of an adapter built against SDK
  1.8 or earlier, in the format that adapter reads, until the next major version; a sender on SDK 1.8 or earlier refuses
  the key of an adapter built against this release. A plugin's floor follows only its `Reeve.PluginAbstractions`
  version, so a plugin and its adapter are built against the same SDK. A key of another size, a value that is not hex and a sealed secret
  too short for X-Wing are refused with an `ArgumentException` that says which, and a null one with an
  `ArgumentNullException`.

### Changed

- Geralt is 4.5.1.

## 1.8.0 - 2026-12-15

### Added

- The plugin permission `workflows.script-host` (`PluginPermissions.WorkflowsScriptHost`) grants
  `IScriptHostServices` to the plugin's workflow blocks. Every call on it acts as the owner of the run that executes
  the block, an administrator included, so the permission is meant for a plugin that runs workflow scripts. It is
  scoped by neither `hosts` nor `deviceTypes`.
- `DeviceRef` (`Reeve.Contracts.Devices`) and `RoomRef` (`Reeve.Contracts.Household`) are the values a workflow port
  of type `Device` (or a device subtype) and `Room` carries. Their JSON form is the id as a string in the `D` format,
  without surrounding whitespace; JSON `null` reads as a null reference, the value of an empty optional port, and any
  other form is refused with a `JsonException`.
- `CSharpScriptEnvironment` (`Reeve.PluginAbstractions`) is the environment a workflow C# script compiles in: the
  assemblies it may use, the namespaces it imports and the globals of `CSharpScriptContext` with the descriptions and
  examples the script editor shows (`CSharpScriptGlobal`). The plugin that runs scripts compiles against it and the
  host describes it to the editor from it. It imports `Microsoft.Extensions.Logging`, so `Logger.LogInformation(...)`
  compiles in a script, and `ReeveWorkflow.Abstractions` with the assemblies of every type `Host` returns, so a script
  names `WorkflowResponse` or `HttpClient` like any other type.

## 1.7.0 - 2026-12-14

### Added

- The `Appliance` device type (`DeviceType.Appliance = 22`, `ApplianceDevice`, `DiscoveredApplianceDevice` with the
  `deviceKind` `appliance`) models a household appliance that runs a programme, as the Matter Operational State
  cluster describes it. `appliance.deviceClass` names the appliance (`ApplianceDeviceClassTokens`: `microwave_oven`,
  `oven`, `cooktop`, `dishwasher`, `laundry_washer`, `laundry_dryer`, `refrigerator`); `appliance.operationalState`
  reads `stopped`, `running`, `paused` or `error`, the four base values of the Matter `OperationalStateEnum`; any
  other state, such as a manufacturer state (0x80 to 0xBF), is reported as null (unknown) and its label does not go
  into `appliance.phase`; `appliance.command` takes the verbs `start`, `pause`, `resume` and `stop`; `appliance.mode`
  selects the programme from the ones the device offers; `appliance.phase` names the phase the programme is in;
  `appliance.remainingTime` counts down in seconds (0 to 259200); `appliance.error` describes the error the appliance
  reports; `appliance.isOn` turns it on or off.
- `SensorDevice` carries `EnergyPrice` (`sensor.energyPrice`, unit `currency_per_kilowatt_hour`) and
  `EnergyPriceCurrency` (`sensor.energyPriceCurrency`, the ISO 4217 alphabetic code), the current electricity price of
  a tariff. The price is in major currency units (a Matter money value divided by 10^DecimalPoints) and is reported
  only for a tariff priced per kilowatt-hour; a tariff priced per kVAh leaves it out. The unit names no currency: the
  sibling capability gives it. `DiscoveredSensorDevice` declares them and `SensorDeviceBuilder` sets them with
  `WithEnergyPrice`, which refuses with an `ArgumentException` a currency that is not three upper-case ASCII letters
  and a price without a currency.

### Changed

- The WIT package is `reeve:plugin@1.0.1`. The documentation of `device-emit-discovered` lists every `deviceKind` the
  host accepts, including `camera`, `chime` and `appliance`, marks the `sensor` fields added since with the SDK that
  added them (`rainDetected` and `freezeDetected` in 1.6.0, `energyPrice` and `energyPriceCurrency` in 1.7.0), and
  states that a WASM guest emitting a kind or field added in a later SDK declares that SDK as its `minSdkVersion`.
- The documentation of `ConfigFlowContext.HostServices` and `InstanceActionContext.HostServices` states the lifetime of the
  host services after `SubmitAsync` returns: in a plugin pool every host service of a config-flow step ends there, so a
  plugin writes the step's audit rows and logs before returning, while an action-flow step's audit sink, logger, issue
  registry, data protector and own-device event sink last as long as the running instance.

## 1.6.0 - 2026-12-12

### Added

- `SensorDevice` carries `RainDetected` (`sensor.rainDetected`) and `FreezeDetected` (`sensor.freezeDetected`),
  `DiscoveredSensorDevice` declares them as toggle features, and `SensorDeviceBuilder` sets them with
  `WithRainDetected` and `WithFreezeDetected`.
- The `Chime` device type (`DeviceType.Chime = 21`, `ChimeDevice`, `DiscoveredChimeDevice`) models a chime that plays
  one of its installed sounds once on command and keeps no on/off state: `chime.command` takes the `play` verb
  (`ChimeCommandTokens`), `chime.sound` selects the sound from the ones the device offers and `chime.enabled` turns
  it on or off.

### Changed

- The constraints state that the primary constructors of the canonical device records are frozen like every other
  plugin contract, as `CanonicalRecordConstructorSignatureTests` already enforced; a new member of an existing record
  is an init-only property.
- `reeve-plugindev` (`pack`, `validate`, `deploy render`, the pre-flight validator), the manifest, build-list and
  host-pattern readers in `Reeve.PluginPackaging`, the capability option filter in `Reeve.PluginAuthoring`, the
  contracts code generator and the Node.js client's inbound queue are split into smaller methods so that none exceeds a
  cognitive complexity of 15, and SonarQube Cloud now reports a method above that limit in every language. Behaviour,
  CLI output, exit codes, pack layout and the public API are unchanged.

## 1.5.4 - 2026-12-10

### Changed

- The Node.js client, the Go and Python guest SDKs and the .NET packages carry small internal cleanups from the static
  analysis pass; behaviour and the public API are unchanged. `IIntegrationSettingsStore` lists its `SaveValueAsync`
  and `GetValueAsync` overloads next to each other.

## 1.5.3 - 2026-12-09

### Changed

- The SDK packages and the `reeve-plugindev` tool take `ReeveWorkflow.Abstractions` from 1.3.1, and the Trigger and
  Block templates pin 1.3.1. A plugin built against `ReeveWorkflow.Abstractions` 1.3 now loads in `reeve-plugindev
  declare`, which shipped 1.2.0 and failed with a missing `ReeveWorkflow.Abstractions` assembly.

## 1.5.2 - 2026-12-09

### Changed

- `FakePluginHostServices.With<T>` names its `impl` parameter in the `ArgumentException` it throws for a type that is
  not an interface, where it named the type parameter `T`.
- The SDK code is clean under the Sonar way comprehensive profile for C#: private helpers lost unused parameters and
  fields, a repeated literal became a constant and a best-effort wait on a task no longer needs an empty `catch`. The
  public API is unchanged.

## 1.5.1

### Changed

- `Reeve.PluginDeployment` and `Reeve.PluginObservation` are AOT-compatible: they are trimmable and build with the
  trimming and AOT analyzers as errors. `ObservationReplay.RunAsync` is marked `RequiresUnreferencedCode` and
  `RequiresDynamicCode`, because it loads the plugin assembly from disk and constructs its factory by reflection; a
  NativeAOT host gets a build warning where it calls it.
- `GeofenceEventType` uses `JsonStringEnumConverter<GeofenceEventType>`, so a source-generated or NativeAOT serializer
  handles `GeofenceEvent` without reflection. The wire format is unchanged: the type is written by its member name and
  read from its name or its number.

## 1.5.0

### Added

- `PluginBuildDigest.Files`, `PluginBuildDigest.DigestOf`, `PluginBuildDigest.IsEntryOnly` and `PluginBuildFile`: a host
  can list the files of a build in the listing's order and compute the build digest from hashes it already has, without
  restating the rule. `PluginBuildDigest.Compute` is built on them and returns what it returned before for every build
  it accepted; it now refuses a build in which two paths encode to the same UTF-8 bytes (a file name that is not valid
  Unicode) instead of digesting it.

## 1.4.0

### Breaking

- The WIT package `ghcr.io/reeve-iot/reeve-wit` 1.0.0, and `latest` with it, is re-published with the current
  `wit/` content, replacing the content published before the SDK split. The `mqtt-subscriber` and `device-driver`
  plugin kinds with their worlds and the `mqtt-publish` import are removed. A consumer that pulled the old 1.0.0 must
  pull it again and drop any guest that implements those kinds or imports `mqtt-publish`; a consumer that pinned the
  old content by digest keeps working from that digest as long as ghcr keeps that untagged version.
- A plugin manifest names its floor `minSdkVersion`, the lowest Reeve SDK version the plugin runs on. It replaces
  `minBackendVersion` at the top level of a committed manifest and in every build of a released one. `reeve-plugindev
  pack` requires the committed `minSdkVersion`, refuses a committed `minBackendVersion` with a message that names the
  rename, and writes each build's `minSdkVersion` as the higher of the committed floor and the
  `Reeve.PluginAbstractions` version in the build's `deps.json`. The manifest reader refuses a manifest that declares
  both names.
- A build runs on a host that provides SDK `H` when `H.Major` equals the floor's major version and `H` is at or above
  the floor. `SdkCompatibility.Judge` in `Reeve.PluginPackaging` decides it and returns the reason code and message:
  `sdk_too_old`, `sdk_major_mismatch` for a different major version in either direction, and `sdk_floor_missing` for a
  build made before the SDK split. `reeve-plugindev validate` reports these codes in place of
  `preflight_min_backend_version_fail` and judges the floor before the shared assembly versions. A `--sdk-version` that
  is not a version is refused as `preflight_sdk_version_invalid`.
- `PluginBuildDeclaration` carries `SdkFloor` in place of `Compatibility`,
  `PluginManifestDocument.SdkFloor` replaces `MinBackendVersion`, `PreflightManifest.SdkFloor` replaces
  `MinBackendVersion`, `PluginBuildsReader.LowestFloor` returns a `SemVer?` and a refusal of `PluginBuildSelector`
  carries the verdict of the floor. The selector judges a flat build's floor like any other.
- A plugin carries no application version range. A build without `minSdkVersion`, whether it has `minBackendVersion`, a
  `compatibility` block or no floor at all, reads as a build without a floor and is refused as `sdk_floor_missing`; a
  manifest that declares `minSdkVersion` beside `minBackendVersion` or a `compatibility` block is invalid, and `pack`
  refuses both and a committed floor in another major version than the `Reeve.PluginAbstractions` it builds against.
  `CompatibilityManifest` is removed. `PluginBuildSelector.Select` takes a non-nullable SDK version, judges the floor
  before the target framework, and its refusal is `PluginBuildRefusal.SdkIncompatible`. `SdkCompatibilityVerdict`
  carries `UpgradingReeveCures`, and `SdkCompatibility.JudgeFloorBound` checks a floor against the SDK version in the
  build's `deps.json` (`sdk_floor_below_build`), which `validate` applies.
- The plugin template, the samples and the examples under `languages/` declare `minSdkVersion` 1.4.0.
- The plugin host-service facades take and return SDK-owned records instead of the host's REST DTOs. `IDeviceReadAccess`,
  `IDeviceControlAccess`, `IDeviceService` and `IScriptHostServices` use `DeviceSummary`, `DeviceDetail`,
  `DeviceCommandResult`, `DeviceHistory` and `DeviceHistoryFilter` of `Reeve.Contracts.Devices`; `ISceneService` and
  `IScriptHostServices` use `SceneSummary`, `SceneDetail` and `SceneActivation` of `Reeve.Contracts.Scenes`;
  `IScriptHostServices` uses `Room` and `Home` of `Reeve.Contracts.Household`; `IWorkflowService`,
  `IScriptHostServices` and `WorkflowVersionRefusedException` use `NewWorkflow`, `WorkflowUpdate`, `WorkflowImport`,
  `WorkflowCreateResult`, `WorkflowUpdateResult`, `WorkflowImportRequirements`,
  `WorkflowCompilationDiagnostic`, `TriggerType` and `ExpressionSchemaNode` of `Reeve.Contracts.Automations`. Their
  members are `required init` properties (inputs keep optional members optional) and drop what only the SPA renders:
  icons, colours, sort orders and tile preferences. A later release adds optional `init` properties only.
- `Reeve.Contracts` no longer holds the REST DTOs `TypedDeviceSummaryResponse`, `TypedDeviceDetailResponse`,
  `DeviceCapabilityResponse`, `DeviceCommandResponse`, `DeviceCommandLogResponse`, `DeviceTelemetrySampleResponse`,
  `DeviceStateEventResponse`, `DeviceHistoryResponse`, `DeviceHistoryQuery`, `DeviceLastEventResponse`,
  `UnmappedPropertyResponse`, `EffectiveDeviceAccessResponse`, `BasicTilePreferencesDto` with its tile types,
  `SceneSummaryResponse`, `SceneResponse`, `SceneDeviceActionResponse`, `SceneActivationResult`, `SkippedSceneAction`,
  `SkippedSceneActionReason`, `RoomResponse`, `HomeResponse`, `CreateWorkflowRequest`, `UpdateWorkflowRequest`,
  `CreateWorkflowResponse`, `UpdateWorkflowResponse`, `IWorkflowSaveAnswer`, `WorkflowSaveOutcome`,
  `DroppedWorkflowSecretResponse`, `CompilationDiagnosticResponse`, `CanvasPathSegmentResponse`,
  `CascadeValidationResult`, `DisabledAutomationInfo`, `WorkflowImportRequest`, `WorkflowImportValidationResult`,
  `TriggerTypeResponse`, `PluginConfigFieldResponse`, `PluginConfigFieldOptionResponse` and
  `ExpressionContextSchemaNode`. The REST validation attributes `NoControlCharactersAttribute` and
  `UnboundedTextAttribute` of `Reeve.Contracts.Validation` are removed too.
- `reeve-plugindev pack --key` signs each build with ML-DSA-65 (FIPS 204, pure mode, empty context), in place of
  Ed25519, and the signature covers the manifest. The payload is the UTF-8 text `reeve-build-v2:<build digest>:<manifest
  digest>`. The manifest digest is the lowercase hex SHA-256 of the RFC 8785 canonical JSON of `reeve-plugin.json`
  without its top-level `signature` and `manifestSha256`, and with `builds` replaced by an array that holds only the
  signed build's entry, itself without `signature` and `manifestSha256`. So `permissions`, the sidecar images and every
  other top-level field are signed, and so are the build's own `minSdkVersion`, `targetFramework` and `sha256`, while
  adding a build leaves the other builds' signatures valid. `pack` writes the digest into each build as
  `manifestSha256`. A single-file artefact signs `reeve-file-v2:<sha256 hex>:<manifest digest>`, a prefix of its own so
  that a build signature never verifies as a single-file one; its manifest digest covers every top-level member except
  `signature` and `manifestSha256`. A signed `pack` refuses a manifest with a number that is not an integer within ±2^53
  and a manifest with a repeated member name anywhere, `builds` included. `PluginManifestDigest` computes the digest;
  `PluginSignatureVerifier.VerifyBuild` (which also takes the build's `targetFramework`) and `VerifySingleFile` take the
  manifest text and report `ManifestMismatch` or `InvalidManifest`; `PluginBuildDigest.Payload` and `SingleFilePayload`
  take the manifest digest. A `reeve-build-v1:` signature is not accepted. The key is the PKCS#8 PEM that
  `openssl genpkey -algorithm ML-DSA-65` writes;
  an Ed25519 key, or any other file, is refused with that command. A `signature` is 4412 base64 characters, and
  `PluginManifestSignatureRules` refuses any other length. A public key is the base64 of 1952 raw bytes. Signing needs
  a platform where .NET has ML-DSA-65: Linux with OpenSSL 3.5 or newer, or Windows with ML-DSA in CNG, not macOS.
  `pack --key` refuses elsewhere and names signing in CI. An encrypted key is refused with the `openssl pkey` command
  that decrypts it. Signing is hedged, so a signed pack is not byte-reproducible: a second run for the same tag yields
  another `reeve-plugin.json`, `layer.tar` and artefact digest. A build's `signature` in a `builds` list is held to the
  same length rule as the top-level one, and `PluginSignatureVerifier` refuses a digest or hash that is not 64
  lowercase hex characters (`InvalidPayload`). The Ed25519 path and the NSec dependency are removed. The host release
  that adopts SDK 1.4.0 verifies ML-DSA-65 only, so a release signed with an Ed25519 key no longer verifies. The
  plugin template's release workflow runs on `ubuntu-26.04`.
- `Reeve.PluginPackaging` verifies build signatures: `PluginSignatureVerifier.VerifyBuild`, `VerifySingleFile` and
  `Verify` take the base64 public key and signature and return a `PluginSignatureResult`.
  `PluginBuildDigest.SingleFilePayload` builds the payload of a single-file artefact beside `PluginBuildDigest.Payload`.
  `PluginBuildsReader` accepts `manifestSha256` in a build.

### Changed

- The SDK is released from this repository, with the history of the platform paths it came from and of
  `reeve-testkit`. 1.4.0 is the first release made here. It carries `Reeve.PluginAbstractions`, `Reeve.Contracts`,
  `Reeve.PluginAuthoring`, `Reeve.Adapters.Protocol`, `Reeve.Adapters.Protocol.MockGateway`,
  `Reeve.Discovery.Contracts`, `Reeve.PluginAuthoring.TestKit` and the `Reeve.PluginDev` tool under their existing
  package ids, all at one version. The TestKit references `Reeve.PluginAbstractions` as a project.
- `Reeve.PluginPackaging`, `Reeve.PluginDeployment` and `Reeve.PluginObservation` are published for the first time, at
  1.4.0, and the plugin template is published as the `Reeve.PluginTemplate` package, installed with
  `dotnet new install Reeve.PluginTemplate::<version>`.
- `Reeve.Ble.Decoding`, published with the SDK up to 1.3.0, is no longer released from this repository. It moves to
  [reeve-plugin-bt](https://github.com/reeve-iot/reeve-plugin-bt), which publishes it from now on.
- `@reeve-iot/workload-client` is released at the SDK version. Every package, the tool, the template and the npm client
  carry `<Version>`.
- A `v<version>` tag publishes the NuGet packages, the npm package with provenance and the WIT package to
  `ghcr.io/reeve-iot/reeve-wit`, then creates the GitHub release. The WIT package is tagged with its own version from
  `wit/reeve-plugin.wit`; a release fails before publishing when that version is already published with different
  content, except for the overwrite of `reeve-wit` 1.0.0 described under Breaking, which applies only while 1.0.0
  holds its pre-split content.
- The assembly version of every SDK assembly is `1.0.0.0`: the major version of `<Version>` followed by zeros. A plugin
  built against one release of the SDK binds to every release of the same major version. The file version is the
  numeric core of `<Version>` and the informational version is `<Version>`.
- `ReeveWorkflow.Abstractions` is referenced as the range `[1.2.0,2.0.0)`, like the `Reeve.Workloads.*` packages.
- `ObserveHostServices`, `ObserveEffects`, `ObserveEffectException`, `ObserveRecordingConsumer`, `ObserveCheckpoints` and
  `JsonStructuralDiff` in `Reeve.PluginObservation` are internal. `ObservationReplay` and its report are the entry
  point.
- Every published library tracks its public API in `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` and runs
  package validation when it is packed. The build refuses `InternalsVisibleTo` in a project under `src/`
  (`REEVE0102`) and comments in C# source (`REEVE0103`).
- The plugin template references the 1.4.0 SDK packages: `Reeve.PluginAbstractions`, `Reeve.PluginAuthoring.TestKit`
  and the `reeve.plugindev` tool. The template is versioned with the SDK, and each release sets these pins to its
  own version.
- The `Reeve.PluginDev` tool package carries `THIRD-PARTY-NOTICES.md`, generated by the build from the third-party
  packages the tool bundles. It lists each package with its licence and reproduces every licence text once. The build
  fails when a bundled package has no licence file and no SPDX expression that the generator holds a text for
  (`REEVE0010`).
