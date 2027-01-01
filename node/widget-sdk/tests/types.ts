import type { DeviceValue, DeviceView, ReeveWidget, Snapshot, Stop } from '../src/index';

interface Config {
  thermostat: string;
}

function temperatureOf(snapshot: Snapshot<DeviceView>): number | undefined {
  if (snapshot.status !== 'ready') return undefined;
  const value = snapshot.value.values['climate.targetTemperature'];
  return typeof value === 'number' ? value : undefined;
}

export async function start(show: (text: string) => void): Promise<Stop | undefined> {
  if (!window.reeve) {
    show('This widget needs a newer version of Reeve');
    return undefined;
  }
  const widget = await window.reeve.connect<Config>();
  const deviceId = widget.config.thermostat;
  const stop = widget.watch({ kind: 'device', id: deviceId }, (snapshot) => {
    show(String(temperatureOf(snapshot) ?? snapshot.status));
  });
  const history = await widget.query({ kind: 'history', deviceId, range: { limit: 10 } });
  show(String(history.telemetry.length));
  await widget.act({ kind: 'deviceCommand', deviceId, values: { 'climate.targetTemperature': 21.5 } });
  widget.log('info', 'Started');
  return stop;
}

export async function refused(widget: ReeveWidget): Promise<void> {
  // @ts-expect-error a widget cannot watch scenes
  widget.watch({ kind: 'scenes' }, () => {});
  // @ts-expect-error a widget cannot watch a helper
  widget.watch({ kind: 'helper', id: 'guest-mode' }, () => {});
  // @ts-expect-error the command has no form
  await widget.act({ kind: 'deviceCommand', deviceId: 'hall', form: 'byValue', values: {} });
  widget.watch({ kind: 'device', id: 'hall' }, (snapshot) => {
    // @ts-expect-error a view has no freshness
    if (snapshot.status === 'ready') widget.log('info', snapshot.value.freshness);
  });
  widget.watch({ kind: 'device', id: 'hall' }, (snapshot) => {
    if (snapshot.status !== 'ready') return;
    // @ts-expect-error a value may be missing
    const value: DeviceValue = snapshot.value.values['climate.temperature'];
    widget.log('info', String(value));
  });
  // @ts-expect-error a command resolves with nothing
  const result: object = await widget.act({ kind: 'deviceCommand', deviceId: 'hall', values: {} });
  widget.log('debug', String(result));
}
