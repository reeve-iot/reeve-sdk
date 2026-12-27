# Devices and their keys

A device has three sides, and each has its record in `$defs` of [`operations.json`](operations.json):

| | Operation | Record for a light |
|---|---|---|
| What it can do | `device.discovered` | `DiscoveredLightDevice` |
| How it is | `device.state` | `LightDevice` |
| What it is told | `input.command` | `DeviceCommand`, a list of values with a key each |

The two records have members of their own, which a schema can check. A command names what it sets with a key, such as
`light.brightness`. This page has the keys of every type of device.

## A key and its value

A key is the type of the device in small letters and the member of its state: `light.brightness` sets what `LightDevice`
reports as `brightness`, and `outlet.power.energy` is `energy` in the member `power` of an `OutletDevice`.

A switch, an outlet and an appliance have channels that a command can set. The table has their keys with empty brackets. A
command puts the `index` of the channel there: `switch.channels[].isOn` arrives as `switch.channels[0].isOn`.

The request of an `input.command` has the device in `sourceId` and the values in `command`. The member of a value that holds it
depends on its kind:

```json
{
  "sourceId": "lamp",
  "command": {
    "deviceType": "Light",
    "values": [
      { "key": "light.isOn", "kind": "Toggle", "boolValue": true },
      { "key": "light.brightness", "kind": "Number", "numberValue": 40 },
      { "key": "light.effect", "kind": "OpenEnum", "textValue": "Sunset" }
    ]
  }
}
```

| Kind | Member | Value |
|---|---|---|
| `Toggle` | `boolValue` | `true` or `false` |
| `Number` | `numberValue` | A number that can have decimals. Round it where the state takes a whole one |
| `Enum` | `tokenValue` | One of the words in the table |
| `OpenEnum` | `textValue` | A word, as the plugin named it in the description of the device |
| `Text` | `textValue` | One line of text |
| `TokenSet` | `tokensValue` | A list of words, as the plugin named them in the description of the device. It can be empty |
| `Color` | `colorValue` | A `ColorValue` |

## What a device can be told

A device seldom has all that its type can have, and much of it can only be read. The description says what yours has, and
`isControllable` what people can set. Some keys can only be read whatever it says, such as the readings of an air purifier,
the `activity` of a vacuum or the `deviceClass` of a cover.

Reeve sends a command only for a key that can be set, and refuses a number or a word that the table does not allow. The
description can narrow that down:

- `minValue`, `maxValue` and `step` count as long as no limit goes beyond the table. If one does, all three are dropped and only
  the limits of the table are left.
- `allowedValues` of an `Enum` are words from the table. A list with none of them counts as all of them.
- `allowedValues` of a `TokenSet` are the words that people can choose from. An empty list allows any word.

Three things are left to the plugin: a number between two steps, a word of an `OpenEnum` that the device does not know, and a
word of an `Enum` that is only reported, such as `jammed` of a lock, when the description lists it.

Describe `boost` and `boostDuration` of a water heater together: Reeve turns a boost on only with its duration in the same
command.

`scenecontroller.lastUsedDial` can only be read. A dial is a channel with `dial.rotated` in its `availableEventTypes`, and
the value is the position of the dial last turned or pressed, counted from 1 among those channels in the order of the list.
Leave it out until a dial is used, and do not describe it for a remote without dials. It is the last used dial, not the
selected one: a remote may change its selected dial without reporting it.

Refuse a key that your plugin does not handle with `NOT_SUPPORTED`. After a command, report the new state with
`device.state`: the answer `{}` says that the command was taken, and changes nothing in Reeve.

## Names and units in a description

The description has most members under the name in the key. These have another one:

| Key | Member of the description |
|---|---|
| `light.isOn`, `fan.isOn`, `airpurifier.isOn` | `state` |
| `fan.percent`, `airpurifier.percent` | `speedPercent` |
| `cover.state` | `stateControl` |
| `outlet.power.power` | `powerWatts` |
| `outlet.power.energy` | `energyKWh` |
| `outlet.power.voltage` | `voltageVolts` |
| `outlet.power.current` | `currentAmperes` |
| `smokecodetector.smokeDetected` | `smoke` |
| `smokecodetector.coDetected` | `carbonMonoxide` |

`climate.setpointMin`, `climate.setpointMax`, `coordinator.networkChannel` and `coordinator.pairedDeviceCount` are only in
the state.

What a channel has is in its list `members`, one entry each with the last part of the key as `member`, such as `brightness`. The
`isOn` of a switch or an outlet is not in that list: the `stateKey` and `isControllable` of the channel describe it. The `isOn` of
an appliance is an entry like the others.

Numbers are in the units of the table everywhere: in a state, in a command and in the limits of a description. The `unit` that a
description gives for one of these keys changes nothing. So the `energy` of an outlet is in watt hours, although its description
calls it `energyKWh`.

## Keys by type

<!-- <keys> -->

### AirPurifier

Described with `deviceKind` `airPurifier` as `DiscoveredAirPurifierDevice`, reported with `type` `AirPurifier` as `AirPurifierDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `airpurifier.isOn` | `Toggle` |  |
| `airpurifier.fanMode` | `Enum` | `stopped`, `low`, `medium`, `high`, `auto` |
| `airpurifier.oscillating` | `Toggle` |  |
| `airpurifier.percent` | `Number` | 0 to 100, in steps of 1, `percent` |
| `airpurifier.presetMode` | `OpenEnum` |  |
| `airpurifier.direction` | `Enum` | `forward`, `reverse` |
| `airpurifier.temperature` | `Number` | `celsius` |
| `airpurifier.humidity` | `Number` | 0 to 100, `percent` |
| `airpurifier.co2` | `Number` | `ppm` |
| `airpurifier.voc` | `Number` | `microgram_per_cubic_meter` |
| `airpurifier.pm1` | `Number` | `microgram_per_cubic_meter` |
| `airpurifier.pm25` | `Number` | `microgram_per_cubic_meter` |
| `airpurifier.pm10` | `Number` | `microgram_per_cubic_meter` |
| `airpurifier.formaldehyde` | `Number` | `microgram_per_cubic_meter` |
| `airpurifier.airQualityIndex` | `Number` | `index` |
| `airpurifier.airQuality` | `Enum` | `good`, `fair`, `moderate`, `poor`, `very_poor`, `extremely_poor` |
| `airpurifier.hepaFilterLife` | `Number` | 0 to 100, `percent` |
| `airpurifier.carbonFilterLife` | `Number` | 0 to 100, `percent` |
| `airpurifier.hepaFilterChange` | `Enum` | `ok`, `warning`, `critical` |
| `airpurifier.carbonFilterChange` | `Enum` | `ok`, `warning`, `critical` |
| `airpurifier.command` | `Enum` | `reset_hepa_filter`, `reset_carbon_filter` |

### AlarmControlPanel

Described with `deviceKind` `alarmControlPanel` as `DiscoveredAlarmControlPanelDevice`, reported with `type` `AlarmControlPanel` as `AlarmControlPanelDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `alarmcontrolpanel.state` | `Enum` | `disarmed`, `armed_home`, `armed_away`, `armed_night`, `armed_vacation`, `armed_custom_bypass`, `pending`, `arming`, `disarming`, `triggered` |
| `alarmcontrolpanel.batteryLow` | `Toggle` |  |

### Appliance

Described with `deviceKind` `appliance` as `DiscoveredApplianceDevice`, reported with `type` `Appliance` as `ApplianceDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `appliance.deviceClass` | `Enum` | `microwave_oven`, `oven`, `cooktop`, `dishwasher`, `laundry_washer`, `laundry_dryer`, `refrigerator` |
| `appliance.operationalState` | `Enum` | `stopped`, `running`, `paused`, `error` |
| `appliance.command` | `Enum` | `start`, `pause`, `resume`, `stop` |
| `appliance.mode` | `OpenEnum` |  |
| `appliance.phase` | `Text` |  |
| `appliance.remainingTime` | `Number` | 0 to 259200, `second` |
| `appliance.error` | `Text` |  |
| `appliance.isOn` | `Toggle` |  |
| `appliance.channels[].targetTemperature` | `Number` | `celsius` |
| `appliance.channels[].currentTemperature` | `Number` | `celsius` |
| `appliance.channels[].temperatureLevel` | `OpenEnum` |  |
| `appliance.channels[].isOn` | `Toggle` |  |

### Camera

Described with `deviceKind` `camera` as `DiscoveredCameraDevice`, reported with `type` `Camera` as `CameraDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `camera.streamState` | `Enum` | `idle`, `streaming`, `unavailable` |
| `camera.motion` | `Toggle` |  |
| `camera.motionDetection` | `Toggle` |  |
| `camera.motionSensitivity` | `Number` | `index` |
| `camera.privacyShutter` | `Toggle` |  |
| `camera.livestreamPrivacy` | `Toggle` |  |
| `camera.recordingPrivacy` | `Toggle` |  |
| `camera.recording` | `Toggle` |  |
| `camera.snapshotRecording` | `Toggle` |  |
| `camera.nightVision` | `Enum` | `on`, `off`, `auto` |
| `camera.nightVisionIllumination` | `Enum` | `on`, `off`, `auto` |
| `camera.hdrMode` | `Toggle` |  |
| `camera.imageFlipHorizontal` | `Toggle` |  |
| `camera.imageFlipVertical` | `Toggle` |  |
| `camera.imageRotation` | `Number` | 0 to 359, `degree` |
| `camera.frameRate` | `Number` | `fps` |
| `camera.pan` | `Number` | `degree` |
| `camera.tilt` | `Number` | `degree` |
| `camera.zoom` | `Number` | 0 to 100, `percent` |
| `camera.ptzPreset` | `OpenEnum` |  |
| `camera.ptzMoving` | `Toggle` |  |
| `camera.microphoneMuted` | `Toggle` |  |
| `camera.microphoneVolume` | `Number` | 0 to 100, `percent` |
| `camera.microphoneAgc` | `Toggle` |  |
| `camera.speakerMuted` | `Toggle` |  |
| `camera.speakerVolume` | `Number` | 0 to 100, `percent` |
| `camera.twoWayTalk` | `Enum` | `none`, `half_duplex`, `full_duplex` |
| `camera.statusLight` | `Toggle` |  |
| `camera.statusLightBrightness` | `Enum` | `auto`, `low`, `medium`, `high` |
| `camera.chimeEnabled` | `Toggle` |  |
| `camera.chimeSound` | `OpenEnum` |  |
| `camera.light` | `Toggle` |  |
| `camera.lightBrightness` | `Number` | 0 to 100, `percent` |

### Chime

Described with `deviceKind` `chime` as `DiscoveredChimeDevice`, reported with `type` `Chime` as `ChimeDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `chime.command` | `Enum` | `play` |
| `chime.sound` | `OpenEnum` |  |
| `chime.enabled` | `Toggle` |  |

### Climate

Described with `deviceKind` `climate` as `DiscoveredClimateDevice`, reported with `type` `Climate` as `ClimateDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `climate.currentTemperature` | `Number` | `celsius` |
| `climate.targetTemperature` | `Number` | `celsius` |
| `climate.setpointMin` | `Number` | `celsius` |
| `climate.setpointMax` | `Number` | `celsius` |
| `climate.mode` | `Enum` | `system_off`, `heat`, `cool`, `auto`, `dry`, `fan_only` |
| `climate.runningState` | `Enum` | `idle`, `heat`, `cool`, `drying`, `fan`, `defrosting`, `preheating` |
| `climate.localTemperatureCalibration` | `Number` | `celsius` |
| `climate.preset` | `Enum` | `comfort`, `eco`, `away`, `boost`, `manual`, `home`, `sleep`, `activity` |
| `climate.position` | `Number` | 0 to 100, `percent` |
| `climate.batteryLow` | `Toggle` |  |
| `climate.workdaysSchedule` | `Text` |  |
| `climate.holidaysSchedule` | `Text` |  |
| `climate.childLock` | `Enum` | `locked`, `unlocked` |
| `climate.awayMode` | `Enum` | `enabled`, `disabled` |
| `climate.autoLock` | `Enum` | `enabled`, `disabled` |
| `climate.windowDetection` | `Enum` | `enabled`, `disabled` |
| `climate.ecoTemperature` | `Number` | `celsius` |
| `climate.comfortTemperature` | `Number` | `celsius` |
| `climate.awayPresetTemperature` | `Number` | `celsius` |
| `climate.boostTime` | `Number` | `minute` |
| `climate.awayPresetDays` | `Number` | `day` |
| `climate.week` | `Enum` | `weekdays_weekend`, `six_one`, `every_day`, `per_day` |
| `climate.heatingSetpoint` | `Number` | `celsius` |
| `climate.coolingSetpoint` | `Number` | `celsius` |
| `climate.currentHumidity` | `Number` | 0 to 100, `percent` |
| `climate.targetHumidity` | `Number` | 0 to 100, `percent` |
| `climate.fanMode` | `Enum` | `auto`, `low`, `medium`, `high`, `turbo` |
| `climate.swingMode` | `Enum` | `off`, `on`, `auto`, `low`, `mid`, `high`, `top` |
| `climate.swingHorizontalMode` | `Enum` | `off`, `on`, `auto`, `low`, `mid`, `high`, `top` |
| `climate.batteryLevel` | `Number` | 0 to 100, `percent` |

### Coordinator

Described with `deviceKind` `coordinator` as `DiscoveredCoordinatorDevice`, reported with `type` `Coordinator` as `CoordinatorDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `coordinator.firmwareVersion` | `Text` |  |
| `coordinator.networkChannel` | `Text` |  |
| `coordinator.networkAddress` | `Text` |  |
| `coordinator.pairedDeviceCount` | `Number` | 0 to 2147483647, `count` |

### Cover

Described with `deviceKind` `cover` as `DiscoveredCoverDevice`, reported with `type` `Cover` as `CoverDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `cover.position` | `Number` | 0 to 100, `percent` |
| `cover.state` | `Enum` | `open`, `close`, `stop`, `opening`, `closing` |
| `cover.moving` | `Toggle` |  |
| `cover.tiltAngle` | `Number` | 0 to 360, `degree` |
| `cover.batteryLow` | `Toggle` |  |
| `cover.tiltPercent` | `Number` | 0 to 100, `percent` |
| `cover.deviceClass` | `Enum` | `garage`, `blind`, `curtain`, `shade` |

### EvCharger

Described with `deviceKind` `evCharger` as `DiscoveredEvChargerDevice`, reported with `type` `EvCharger` as `EvChargerDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `evcharger.state` | `Enum` | `not_plugged_in`, `plugged_in_no_demand`, `plugged_in_demand`, `plugged_in_charging`, `plugged_in_discharging`, `session_ending`, `fault` |
| `evcharger.chargingEnabled` | `Toggle` |  |
| `evcharger.maximumChargeCurrent` | `Number` | `ampere` |
| `evcharger.circuitCapacity` | `Number` | `ampere` |
| `evcharger.sessionEnergy` | `Number` | `watt_hour` |
| `evcharger.sessionDuration` | `Number` | `second` |
| `evcharger.power` | `Number` | `watt` |
| `evcharger.energy` | `Number` | `watt_hour` |
| `evcharger.mode` | `OpenEnum` |  |
| `evcharger.fault` | `Text` |  |
| `evcharger.stateOfCharge` | `Number` | 0 to 100, `percent` |

### Fan

Described with `deviceKind` `fan` as `DiscoveredFanDevice`, reported with `type` `Fan` as `FanDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `fan.isOn` | `Toggle` |  |
| `fan.fanMode` | `Enum` | `stopped`, `low`, `medium`, `high`, `auto` |
| `fan.oscillating` | `Toggle` |  |
| `fan.batteryLow` | `Toggle` |  |
| `fan.percent` | `Number` | 0 to 100, in steps of 1, `percent` |
| `fan.presetMode` | `OpenEnum` |  |
| `fan.direction` | `Enum` | `forward`, `reverse` |

### GasDetector

Described with `deviceKind` `gasDetector` as `DiscoveredGasDetectorDevice`, reported with `type` `GasDetector` as `GasDetectorDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `gasdetector.gasDetected` | `Toggle` |  |
| `gasdetector.gasConcentration` | `Number` | `ppm` |
| `gasdetector.testMode` | `Toggle` |  |
| `gasdetector.batteryLevel` | `Number` | 0 to 100, `percent` |
| `gasdetector.batteryLow` | `Toggle` |  |
| `gasdetector.endOfLife` | `Toggle` |  |
| `gasdetector.faultDetected` | `Toggle` |  |
| `gasdetector.muted` | `Toggle` |  |
| `gasdetector.sensitivity` | `Enum` | `low`, `standard`, `high` |
| `gasdetector.alarmState` | `Enum` | `normal`, `warning`, `critical` |

### Humidifier

Described with `deviceKind` `humidifier` as `DiscoveredHumidifierDevice`, reported with `type` `Humidifier` as `HumidifierDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `humidifier.isOn` | `Toggle` |  |
| `humidifier.currentHumidity` | `Number` | 0 to 100, `percent` |
| `humidifier.targetHumidity` | `Number` | 0 to 100, `percent` |
| `humidifier.mode` | `OpenEnum` |  |
| `humidifier.deviceClass` | `Enum` | `humidifier`, `dehumidifier` |
| `humidifier.batteryLow` | `Toggle` |  |

### Light

Described with `deviceKind` `light` as `DiscoveredLightDevice`, reported with `type` `Light` as `LightDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `light.isOn` | `Toggle` |  |
| `light.brightness` | `Number` | 0 to 100, `percent` |
| `light.colorTemperature` | `Number` | 1000 to 12000, `kelvin` |
| `light.color` | `Color` |  |
| `light.effect` | `OpenEnum` |  |
| `light.transition` | `Number` | 0 to 300, `second` |
| `light.colorMode` | `OpenEnum` |  |
| `light.effectSpeed` | `Number` | 0 to 100, in steps of 1, `percent` |
| `light.musicMode` | `Toggle` |  |
| `light.musicEffect` | `OpenEnum` |  |

### Lock

Described with `deviceKind` `lock` as `DiscoveredLockDevice`, reported with `type` `Lock` as `LockDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `lock.lockState` | `Enum` | `locked`, `unlocked`, `jammed`, `unknown`, `locking`, `unlocking`, `unlatched` |
| `lock.batteryLevel` | `Number` | 0 to 100, `percent` |
| `lock.batteryLow` | `Toggle` |  |
| `lock.doorState` | `Enum` | `open`, `closed`, `opening`, `closing`, `ajar` |
| `lock.changedBy` | `Text` |  |

### MediaPlayer

Described with `deviceKind` `mediaPlayer` as `DiscoveredMediaPlayerDevice`, reported with `type` `MediaPlayer` as `MediaPlayerDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `mediaplayer.state` | `Enum` | `off`, `idle`, `playing`, `paused`, `buffering`, `standby`, `on` |
| `mediaplayer.volume` | `Number` | 0 to 100, `percent` |
| `mediaplayer.isMuted` | `Toggle` |  |
| `mediaplayer.source` | `OpenEnum` |  |
| `mediaplayer.soundMode` | `OpenEnum` |  |
| `mediaplayer.mediaTitle` | `Text` |  |
| `mediaplayer.mediaArtist` | `Text` |  |
| `mediaplayer.command` | `Enum` | `play`, `pause`, `stop`, `next`, `previous` |
| `mediaplayer.position` | `Number` | `second` |
| `mediaplayer.duration` | `Number` | `second` |
| `mediaplayer.isOn` | `Toggle` |  |

### Outlet

Described with `deviceKind` `outlet` as `DiscoveredOutletDevice`, reported with `type` `Outlet` as `OutletDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `outlet.power.power` | `Number` | `watt` |
| `outlet.power.energy` | `Number` | `watt_hour` |
| `outlet.power.voltage` | `Number` | `volt` |
| `outlet.power.current` | `Number` | `ampere` |
| `outlet.backlight` | `Toggle` |  |
| `outlet.powerOnBehavior` | `Enum` | `stay_off`, `turn_on`, `previous` |
| `outlet.childLock` | `Enum` | `locked`, `unlocked` |
| `outlet.indicatorMode` | `OpenEnum` |  |
| `outlet.channels[].isOn` | `Toggle` |  |
| `outlet.channels[].brightness` | `Number` | 0 to 100, `percent` |

### SceneController

Described with `deviceKind` `sceneController` as `DiscoveredSceneControllerDevice`, reported with `type` `SceneController` as `SceneControllerDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `scenecontroller.batteryLevel` | `Number` | 0 to 100, `percent` |
| `scenecontroller.batteryLow` | `Toggle` |  |
| `scenecontroller.lastUsedDial` | `Number` | 1 to 2147483647, in steps of 1, `index` |

### Sensor

Described with `deviceKind` `sensor` as `DiscoveredSensorDevice`, reported with `type` `Sensor` as `SensorDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `sensor.temperature` | `Number` | `celsius` |
| `sensor.humidity` | `Number` | 0 to 100, `percent` |
| `sensor.illuminance` | `Number` | `lux` |
| `sensor.pressure` | `Number` | `hectopascal` |
| `sensor.motionDetected` | `Toggle` |  |
| `sensor.batteryLevel` | `Number` | 0 to 100, `percent` |
| `sensor.batteryLow` | `Toggle` |  |
| `sensor.linkQuality` | `Number` | 0 to 255, `lqi` |
| `sensor.contactOpen` | `Toggle` |  |
| `sensor.co2` | `Number` | `ppm` |
| `sensor.voc` | `Number` | `microgram_per_cubic_meter` |
| `sensor.pm1` | `Number` | `microgram_per_cubic_meter` |
| `sensor.pm25` | `Number` | `microgram_per_cubic_meter` |
| `sensor.pm10` | `Number` | `microgram_per_cubic_meter` |
| `sensor.formaldehyde` | `Number` | `microgram_per_cubic_meter` |
| `sensor.airQualityIndex` | `Number` | `index` |
| `sensor.soilMoisture` | `Number` | 0 to 100, `percent` |
| `sensor.noise` | `Number` | `decibel` |
| `sensor.uvIndex` | `Number` | `index` |
| `sensor.power` | `Number` | `watt` |
| `sensor.energy` | `Number` | `watt_hour` |
| `sensor.voltage` | `Number` | `volt` |
| `sensor.current` | `Number` | `ampere` |
| `sensor.occupancyDetected` | `Toggle` |  |
| `sensor.presenceDetected` | `Toggle` |  |
| `sensor.leakDetected` | `Toggle` |  |
| `sensor.vibrationDetected` | `Toggle` |  |
| `sensor.tamperDetected` | `Toggle` |  |
| `sensor.gasDetected` | `Toggle` |  |
| `sensor.flow` | `Number` | `cubic_meter_per_hour` |
| `sensor.carbonMonoxide` | `Number` | `ppm` |
| `sensor.nitrogenDioxide` | `Number` | `microgram_per_cubic_meter` |
| `sensor.ozone` | `Number` | `microgram_per_cubic_meter` |
| `sensor.radon` | `Number` | `becquerel_per_cubic_meter` |
| `sensor.rainDetected` | `Toggle` |  |
| `sensor.freezeDetected` | `Toggle` |  |
| `sensor.energyPrice` | `Number` | `currency_per_kilowatt_hour` |
| `sensor.energyPriceCurrency` | `Text` |  |

### Siren

Described with `deviceKind` `siren` as `DiscoveredSirenDevice`, reported with `type` `Siren` as `SirenDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `siren.isOn` | `Toggle` |  |
| `siren.tone` | `OpenEnum` |  |
| `siren.volume` | `Number` | 0 to 100, `percent` |
| `siren.duration` | `Number` | 0 to 86400, `second` |
| `siren.strobe` | `Toggle` |  |

### SmokeCoDetector

Described with `deviceKind` `smokeCoDetector` as `DiscoveredSmokeCoDetectorDevice`, reported with `type` `SmokeCoDetector` as `SmokeCoDetectorDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `smokecodetector.smokeDetected` | `Toggle` |  |
| `smokecodetector.coDetected` | `Toggle` |  |
| `smokecodetector.coPpm` | `Number` | `ppm` |
| `smokecodetector.testMode` | `Toggle` |  |
| `smokecodetector.batteryLevel` | `Number` | 0 to 100, `percent` |
| `smokecodetector.batteryLow` | `Toggle` |  |
| `smokecodetector.endOfLife` | `Toggle` |  |
| `smokecodetector.faultDetected` | `Toggle` |  |
| `smokecodetector.muted` | `Toggle` |  |
| `smokecodetector.sensitivity` | `Enum` | `low`, `standard`, `high` |
| `smokecodetector.alarmState` | `Enum` | `normal`, `warning`, `critical` |

### Switch

Described with `deviceKind` `switch` as `DiscoveredSwitchDevice`, reported with `type` `Switch` as `SwitchDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `switch.backlight` | `Toggle` |  |
| `switch.powerOnBehavior` | `Enum` | `stay_off`, `turn_on`, `previous` |
| `switch.childLock` | `Enum` | `locked`, `unlocked` |
| `switch.indicatorMode` | `OpenEnum` |  |
| `switch.channels[].isOn` | `Toggle` |  |

### Vacuum

Described with `deviceKind` `vacuum` as `DiscoveredVacuumDevice`, reported with `type` `Vacuum` as `VacuumDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `vacuum.activity` | `Enum` | `cleaning`, `docked`, `idle`, `paused`, `returning`, `error` |
| `vacuum.command` | `Enum` | `start`, `pause`, `stop`, `return_to_base`, `locate` |
| `vacuum.fanSpeed` | `OpenEnum` |  |
| `vacuum.batteryLevel` | `Number` | 0 to 100, `percent` |
| `vacuum.selectedAreas` | `TokenSet` |  |
| `vacuum.currentArea` | `OpenEnum` |  |

### Valve

Described with `deviceKind` `valve` as `DiscoveredValveDevice`, reported with `type` `Valve` as `ValveDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `valve.isOpen` | `Toggle` |  |
| `valve.state` | `Enum` | `opening`, `closing`, `stopped` |
| `valve.position` | `Number` | 0 to 100, `percent` |
| `valve.batteryLow` | `Toggle` |  |

### WaterHeater

Described with `deviceKind` `waterHeater` as `DiscoveredWaterHeaterDevice`, reported with `type` `WaterHeater` as `WaterHeaterDevice`.

| Key | Kind | Values |
| --- | --- | --- |
| `waterheater.isOn` | `Toggle` |  |
| `waterheater.currentTemperature` | `Number` | `celsius` |
| `waterheater.targetTemperature` | `Number` | `celsius` |
| `waterheater.mode` | `OpenEnum` |  |
| `waterheater.awayMode` | `Toggle` |  |
| `waterheater.boost` | `Toggle` |  |
| `waterheater.boostDuration` | `Number` | 1 to 4294967295, `second` |

<!-- </keys> -->
