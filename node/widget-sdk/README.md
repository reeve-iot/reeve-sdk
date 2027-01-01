# @reeve-iot/widget-sdk

The types of the API that a [Reeve](https://reeve-iot.dev) custom widget gets in `window.reeve`, and a mock of that API
for the widget's tests. The package has no runtime and no dependencies: Reeve itself provides `window.reeve`.

The sandbox, the manifest and the rules a widget follows are described in
[custom widgets](https://github.com/reeve-iot/reeve/blob/main/docs/reference/custom-widgets.md).

## Install

```bash
npm install --save-dev @reeve-iot/widget-sdk
```

The manifest declares `minSdkVersion` (see [Versions](#versions)), and under `capabilities` what the widget uses. A
widget without `minSdkVersion` is a version 1 widget and has no use for this API.

| Call | Capability |
|---|---|
| `watch` | `realtime` |
| `act` | `action-execute` |
| `query` | `history-query` |

## TypeScript

Import types only. The root of the package holds no code.

```ts
import type {} from '@reeve-iot/widget-sdk'

interface Config {
  thermostat: string
}

async function start(root: HTMLElement) {
  if (!window.reeve) {
    root.textContent = 'This widget needs a newer version of Reeve'
    return
  }
  const widget = await window.reeve.connect<Config>()
  const id = widget.config.thermostat

  widget.watch({ kind: 'device', id }, (snapshot) => {
    if (snapshot.status !== 'ready') {
      root.textContent = snapshot.status
      return
    }
    const target = snapshot.value.values['climate.targetTemperature']
    root.textContent = target === undefined ? 'No value' : String(target)
  })

  root.onclick = () => {
    widget
      .act({ kind: 'deviceCommand', deviceId: id, values: { 'climate.targetTemperature': 21.5 } })
      .catch((error: Error) => widget.log('warn', error.message))
  }
}
```

## Plain JavaScript

A reference comment gives an editor the same types:

```js
/// <reference types="@reeve-iot/widget-sdk" />

window.reeve?.connect().then((widget) => {
  widget.watch({ kind: 'device', id: String(widget.config.thermostat) }, (snapshot) => {
    document.body.textContent = snapshot.status === 'ready' ? snapshot.value.name : snapshot.status
  })
})
```

## Behaviour to plan for

- The first snapshot of `watch` may already be `ready`. A sensor is `loading` until Reeve knows whether it reports.
- A capability without a value is not in `values`, and a `TokenSet` never is.
- `capabilities` and `values` of a device may both be empty while it is offline.
- In `query`, `key` narrows `telemetry` only: `stateEvents` has every property. `range.limit` is a positive whole number
  and counts for each list.
- A `ready` snapshot comes only when something in the view or `stale` changed, not with every report of a device. A
  control that moves before the device confirms it, such as a slider, is put back by the widget when `act` rejects, and
  after a time without a new value.
- A resolved `act` means that the command was sent. The new value arrives through `watch`.
- The message of an error is text for people. It may change in any release.
- For light and dark, use `light-dark()` or system colours, and do not set `color-scheme`. Reeve sets it on the `<html>`
  of the widget, to `light` or `dark`, before `connect()` resolves and when the resident switches the theme. The
  mock sets no `color-scheme`.

## Testing

`@reeve-iot/widget-sdk/testing` is a CommonJS module that stands in for Reeve. With a DOM environment, such as jsdom:

```ts
import { createMockReeve } from '@reeve-iot/widget-sdk/testing'
import manifest from '../widget.json'

const mock = createMockReeve({
  manifest,
  config: { thermostat: 'hall' },
  devices: [{ id: 'hall', name: 'Hall', values: { 'climate.targetTemperature': 21 } }],
})
window.reeve = mock.reeve
await import('../src/widget')

document.body.click()
expect(mock.commands).toEqual([{ deviceId: 'hall', values: { 'climate.targetTemperature': 21.5 } }])
mock.update('hall', { values: { 'climate.targetTemperature': 21.5 } })
await Promise.resolve()
```

| Member | Does |
|---|---|
| `reeve` | What the widget gets |
| `update(id, patch)` | Changes a device, or brings a removed one back. `values` are merged, and a value of `undefined` removes the key |
| `remove(id)`, `fail(id, message)` | The watchers get `missing`, or `failed` |
| `disconnect()`, `reconnect()` | `stale` on and off |
| `commands`, `logs` | What was sent to a device, and what was logged |
| `confirmCritical` | `true` by default. `false` is a resident who declines a critical command |
| `failCommands(message?)` | The next commands reject, until it is called without a message |

The option `history` is a function that answers `query`. Without it the history is empty. The mock hands out what it
returns, without applying `key` or `range`.

The mock refuses, as Reeve does:

- a manifest without a semantic version in `minSdkVersion`;
- a capability that the manifest does not declare;
- a device that no `Device` or `DeviceList` binding of the settings names;
- a device that is not there, and a person who may not control it;
- a command without values, and a declined critical command;
- a `range.limit` that is not a positive whole number;
- when the device lists capabilities: a key that cannot be controlled, a value of the wrong type, a number outside
  `min` and `max`, a token outside `allowedTokens`, and a channel member that takes no command.

A refused command is not in `commands`. A listener is never called before the call that caused it returns, and a command
changes no value: the test calls `update`, as a device would report.

A command that the mock accepts can still be refused by Reeve. The mock does not check:

- that a device id is a UUID: it accepts any text;
- any key or value of a device that lists no capabilities;
- the ranges and tokens that Reeve's device model sets beyond what the test lists;
- whether a channel has a member besides `isOn`, or that member's own range and controllability;
- the length and the characters of a text, the number of values and tokens, or the parts of a colour;
- capabilities that are only accepted together, such as a water heater's boost and its duration.

## Versions

The version of this package is the version of the [Reeve SDK](https://github.com/reeve-iot/reeve-sdk). Put the version
you build against into `minSdkVersion` of the manifest:

```json
{ "minSdkVersion": "<version of this package>" }
```

A Reeve that provides an older SDK, or another major version of it, refuses to install the widget. A member that is
added later is documented with the SDK version that added it. `minBackendVersion` may not stand beside
`minSdkVersion`.
