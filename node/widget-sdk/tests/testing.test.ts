import { describe, expect, it } from 'vitest';

import type { CommandValue, DeviceCapability, DeviceView, ReeveWidget, Snapshot } from '../src/index';
import { createMockReeve, type MockOptions } from '../src/testing';

const manifest = {
  id: 'thermostat',
  minSdkVersion: '1.20.0',
  capabilities: ['realtime', 'action-execute', 'history-query'],
  dataBindings: [
    { name: 'thermostat', type: 'Device' },
    { name: 'lights', type: 'DeviceList' },
    { name: 'room', type: 'Room' },
  ],
};

const config = { thermostat: 'hall', lights: ['lamp', 'gone'], room: 'attic', unit: 'C' };

function capability(key: string, overrides: Partial<DeviceCapability> = {}): DeviceCapability {
  return { key, kind: 'Number', label: key, controllable: true, isCritical: false, ...overrides };
}

const hall = {
  id: 'hall',
  name: 'Hall',
  capabilities: [
    capability('climate.targetTemperature'),
    capability('climate.temperature', { controllable: false }),
    capability('lock.locked', { kind: 'Toggle', isCritical: true }),
    capability('switch.channels', {
      kind: 'Channel',
      isCritical: true,
      channels: [
        { number: 1, label: 'Left', controllable: true },
        { number: 2, label: 'Right', controllable: false },
      ],
    }),
  ],
  values: { 'climate.targetTemperature': 21, 'climate.temperature': 19.5 },
};

function mockOf(overrides: Partial<MockOptions> = {}) {
  return createMockReeve({ manifest, config, devices: [hall, { id: 'lamp' }, { id: 'attic' }], ...overrides });
}

async function flush(): Promise<void> {
  await Promise.resolve();
}

async function watching(widget: ReeveWidget, id = 'hall') {
  const seen: Snapshot<DeviceView>[] = [];
  const stop = widget.watch({ kind: 'device', id }, (snapshot) => seen.push(snapshot));
  await flush();
  return { seen, stop };
}

function ready(snapshot: Snapshot<DeviceView> | undefined) {
  if (snapshot?.status !== 'ready') throw new Error(`Expected a ready snapshot, got ${snapshot?.status}`);
  return snapshot;
}

function command(values: Record<string, CommandValue>, deviceId = 'hall') {
  return { kind: 'deviceCommand', deviceId, values } as const;
}

describe('connect', () => {
  it('gives the widget its settings', async () => {
    const widget = await mockOf().reeve.connect();

    expect(widget.config).toEqual(config);
  });

  it.each(['2.0.0-alpha.1', '1.20.0+build.5'])('connects a manifest with minSdkVersion %s', async (minSdkVersion) => {
    await expect(mockOf({ manifest: { minSdkVersion } }).reeve.connect()).resolves.toBeDefined();
  });

  it.each([undefined, '', '2', '1.20', 'v1.20.0', '01.20.0', '1.20.0 '])(
    'refuses a manifest with minSdkVersion %j',
    async (minSdkVersion) => {
      const mock = mockOf({ manifest: minSdkVersion === undefined ? {} : { minSdkVersion } });

      await expect(mock.reeve.connect()).rejects.toThrow('Declare "minSdkVersion" in the manifest');
    },
  );
});

describe('watch', () => {
  it('delivers loading and then the device, never before it returns', async () => {
    const widget = await mockOf().reeve.connect();
    const seen: Snapshot<DeviceView>[] = [];

    widget.watch({ kind: 'device', id: 'hall' }, (snapshot) => seen.push(snapshot));
    expect(seen).toEqual([]);
    await flush();

    expect(seen.map((snapshot) => snapshot.status)).toEqual(['loading', 'ready']);
    expect(ready(seen[1]).value).toMatchObject({ id: 'hall', name: 'Hall', canControl: true });
    expect(ready(seen[1]).stale).toBe(false);
  });

  it('fills what the test did not give', async () => {
    const widget = await mockOf().reeve.connect();

    const { seen } = await watching(widget, 'lamp');

    expect(ready(seen.at(-1)).value).toEqual({
      id: 'lamp',
      name: 'lamp',
      roomId: null,
      roomName: null,
      type: 'Unknown',
      availability: 'Online',
      silent: false,
      canControl: true,
      capabilities: [],
      values: {},
    });
  });

  it('skips loading for a device that already has a watcher', async () => {
    const widget = await mockOf().reeve.connect();
    const first = await watching(widget);

    const second = await watching(widget);
    first.stop();
    second.stop();
    const third = await watching(widget);

    expect(second.seen.map((snapshot) => snapshot.status)).toEqual(['ready']);
    expect(third.seen.map((snapshot) => snapshot.status)).toEqual(['loading', 'ready']);
  });

  it('reports a bound device that is not there as missing', async () => {
    const widget = await mockOf().reeve.connect();

    const { seen } = await watching(widget, 'gone');

    expect(seen.map((snapshot) => snapshot.status)).toEqual(['loading', 'missing']);
  });

  it.each([
    ['attic', manifest, 'Access denied: Device not bound to widget'],
    ['stranger', manifest, 'Access denied: Device not bound to widget'],
    ['hall', { ...manifest, capabilities: [] }, 'Capability not declared: realtime'],
  ])('fails for %s', async (id, declared, message) => {
    const mock = mockOf({ manifest: declared });
    const widget = await mock.reeve.connect();

    const { seen } = await watching(widget, id);
    mock.disconnect();
    await flush();

    expect(seen).toEqual([{ status: 'failed', message }]);
  });

  it('calls nothing after stop, also what was on its way', async () => {
    const mock = mockOf();
    const widget = await mock.reeve.connect();
    const { seen, stop } = await watching(widget);

    mock.update('hall', { silent: true });
    stop();
    stop();
    mock.remove('hall');
    await flush();

    expect(seen).toHaveLength(2);
  });
});

describe('changes', () => {
  it('delivers an update that changes something, and only then', async () => {
    const mock = mockOf();
    const widget = await mock.reeve.connect();
    const { seen } = await watching(widget);

    mock.update('hall', { values: { 'climate.targetTemperature': 21 } });
    mock.update('hall', { values: { 'climate.targetTemperature': 22 }, availability: 'Offline' });
    expect(seen).toHaveLength(2);
    await flush();

    expect(seen).toHaveLength(3);
    expect(ready(seen[2]).value.availability).toBe('Offline');
    expect(ready(seen[2]).value.values).toEqual({
      'climate.targetTemperature': 22,
      'climate.temperature': 19.5,
    });
  });

  it('removes a value that is updated to undefined', async () => {
    const mock = mockOf();
    const widget = await mock.reeve.connect();
    const { seen } = await watching(widget);

    mock.update('hall', { values: { 'climate.temperature': undefined } });
    await flush();

    expect(ready(seen.at(-1)).value.values).toEqual({ 'climate.targetTemperature': 21 });
  });

  it('reports removal and failure, and recovers from a failure with an update', async () => {
    const mock = mockOf();
    const widget = await mock.reeve.connect();
    const { seen } = await watching(widget);

    mock.fail('hall', 'Gateway timeout');
    mock.update('hall', {});
    mock.remove('hall');
    await flush();

    expect(seen.slice(2)).toEqual([
      { status: 'failed', message: 'Gateway timeout' },
      expect.objectContaining({ status: 'ready' }),
      { status: 'missing' },
    ]);
  });

  it('brings a removed device back with an update', async () => {
    const mock = mockOf();
    const widget = await mock.reeve.connect();
    const { seen } = await watching(widget);

    mock.remove('hall');
    expect(() => mock.fail('hall', 'no')).toThrow('hall');
    mock.update('hall', { availability: 'Offline' });
    await flush();

    expect(seen.slice(2).map((snapshot) => snapshot.status)).toEqual(['missing', 'ready']);
    expect(ready(seen.at(-1)).value).toMatchObject({ name: 'Hall', availability: 'Offline' });
  });

  it('marks values stale while disconnected', async () => {
    const mock = mockOf();
    const widget = await mock.reeve.connect();
    const first = await watching(widget);

    mock.disconnect();
    const second = await watching(widget);
    mock.reconnect();
    await flush();

    expect(first.seen.slice(2).map((snapshot) => ready(snapshot).stale)).toEqual([true, false]);
    expect(second.seen.map((snapshot) => ready(snapshot).stale)).toEqual([true, false]);
  });

  it('hands out copies', async () => {
    const mock = mockOf();
    const widget = await mock.reeve.connect();
    const { seen } = await watching(widget);

    ready(seen[1]).value.name = 'Changed by the widget';
    const later = await watching(widget);

    expect(ready(later.seen[0]).value.name).toBe('Hall');
  });

  it.each(['update', 'remove', 'fail'] as const)('throws when %s names an unknown device', (member) => {
    const mock = mockOf();
    const calls = {
      update: () => mock.update('stranger', {}),
      remove: () => mock.remove('stranger'),
      fail: () => mock.fail('stranger', 'no'),
    };

    expect(calls[member]).toThrow('stranger');
  });
});

describe('act', () => {
  it('records the command at once and changes no value', async () => {
    const mock = mockOf();
    const widget = await mock.reeve.connect();
    const { seen } = await watching(widget);

    const sent = widget.act(command({ 'climate.targetTemperature': 21.5 }));

    expect(mock.commands).toEqual([{ deviceId: 'hall', values: { 'climate.targetTemperature': 21.5 } }]);
    await expect(sent).resolves.toBeUndefined();
    expect(seen).toHaveLength(2);
  });

  it('accepts any key of a device that lists no capabilities', async () => {
    const mock = mockOf();
    const widget = await mock.reeve.connect();

    await widget.act(command({ 'switch.isOn': true }, 'lamp'));

    expect(mock.commands).toHaveLength(1);
  });

  it('accepts a controllable channel and a confirmed critical command', async () => {
    const mock = mockOf();
    const widget = await mock.reeve.connect();

    await widget.act(command({ 'switch.channels[1].isOn': true, 'lock.locked': false }));

    expect(mock.commands).toHaveLength(1);
  });

  it.each([
    ['an undeclared capability', { manifest: { ...manifest, capabilities: ['realtime'] } }, 'hall',
      'climate.targetTemperature', 'Capability not declared: action-execute'],
    ['an unbound device', {}, 'attic', 'switch.isOn', 'Access denied: Device not bound to widget'],
    ['a device that is not there', {}, 'gone', 'switch.isOn', 'Device not found: gone'],
    ['a person who may not control', { devices: [{ ...hall, canControl: false }] }, 'hall',
      'climate.targetTemperature', 'may not control'],
    ['a capability that is only read', {}, 'hall', 'climate.temperature', 'controllable'],
    ['an unknown capability', {}, 'hall', 'climate.mode', 'controllable'],
    ['a channel that is only read', {}, 'hall', 'switch.channels[2].isOn', 'controllable'],
    ['an unknown channel', {}, 'hall', 'switch.channels[3].isOn', 'controllable'],
  ])('refuses %s', async (_case, overrides, deviceId, key, message) => {
    const mock = mockOf(overrides);
    const widget = await mock.reeve.connect();

    await expect(widget.act(command({ [key]: true }, deviceId))).rejects.toThrow(message);
    expect(mock.commands).toEqual([]);
  });

  it.each(['lock.locked', 'switch.channels[1].isOn'])('does not send %s when the resident declines', async (key) => {
    const mock = mockOf();
    mock.confirmCritical = false;
    const widget = await mock.reeve.connect();

    await expect(widget.act(command({ [key]: true }))).rejects.toThrow(
      'Not sent: the critical action was not confirmed.',
    );
    expect(mock.commands).toEqual([]);
  });

  it('asks nothing for a command that is not critical', async () => {
    const mock = mockOf();
    mock.confirmCritical = false;
    const widget = await mock.reeve.connect();

    await widget.act(command({ 'climate.targetTemperature': 20 }));

    expect(mock.commands).toHaveLength(1);
  });

  it('asks the resident before it learns that a device is not there', async () => {
    const mock = mockOf();
    mock.confirmCritical = false;
    const widget = await mock.reeve.connect();

    await expect(widget.act(command({ 'switch.isOn': true }, 'gone'))).rejects.toThrow('not confirmed');
  });

  it('fails commands until told to stop', async () => {
    const mock = mockOf();
    const widget = await mock.reeve.connect();

    mock.failCommands('Device did not answer');
    await expect(widget.act(command({ 'climate.targetTemperature': 20 }))).rejects.toThrow('Device did not answer');
    await expect(widget.act(command({ 'switch.isOn': true }, 'lamp'))).rejects.toThrow('Device did not answer');
    expect(mock.commands).toEqual([]);
    mock.failCommands();
    await widget.act(command({ 'climate.targetTemperature': 20 }));

    expect(mock.commands).toHaveLength(1);
  });
});

describe('act, values of a listed capability', () => {
  const capabilities = [
    capability('level', { min: 10, max: 20 }),
    capability('open', { kind: 'Toggle' }),
    capability('mode', { kind: 'Enum', allowedTokens: ['heat', 'cool'] }),
    capability('scene', { kind: 'OpenEnum' }),
    capability('note', { kind: 'Text' }),
    capability('areas', { kind: 'TokenSet', allowedTokens: ['kitchen', 'hall'] }),
    capability('colour', { kind: 'Color' }),
    ...['switch', 'outlet', 'appliance'].map((root) =>
      capability(`${root}.channels`, {
        kind: 'Channel',
        channels: [{ number: 1, label: 'One', controllable: true }],
      }),
    ),
    capability('heldback.channels', {
      kind: 'Channel',
      controllable: false,
      channels: [{ number: 1, label: 'One', controllable: true }],
    }),
  ];

  async function sending(key: string, value: unknown) {
    const mock = mockOf({ devices: [{ id: 'hall', capabilities }] });
    const widget = await mock.reeve.connect();
    const sent = widget.act(command({ [key]: value as CommandValue }));
    return { mock, sent };
  }

  it.each<[string, unknown]>([
    ['level', 10],
    ['level', 20],
    ['level', ' 1.5e1 '],
    ['open', false],
    ['mode', 'cool'],
    ['scene', 'anything'],
    ['note', ''],
    ['areas', []],
    ['areas', ['hall', 'kitchen']],
    ['colour', { red: 1, green: 2, blue: 3 }],
    ['switch.channels[1].isOn', true],
    ['outlet.channels[1].brightness', 100],
    ['appliance.channels[1].targetTemperature', -18],
    ['appliance.channels[1].temperatureLevel', 'high'],
  ])('sends %s = %j', async (key, value) => {
    const { mock, sent } = await sending(key, value);

    await sent;

    expect(mock.commands).toEqual([{ deviceId: 'hall', values: { [key]: value } }]);
  });

  it.each<[string, unknown]>([
    ['level', 9.5],
    ['level', 21],
    ['level', true],
    ['level', ''],
    ['level', '0x10'],
    ['level', NaN],
    ['open', 'true'],
    ['open', 1],
    ['mode', 'auto'],
    ['mode', 1],
    ['scene', 1],
    ['note', false],
    ['areas', 'hall'],
    ['areas', ['attic']],
    ['areas', [1]],
    ['colour', 'red'],
    ['colour', [1, 2, 3]],
    ['switch.channels', true],
    ['switch.channels[1].isOn', 'on'],
    ['switch.channels[1].brightness', 50],
    ['switch.channels[01].isOn', true],
    ['outlet.channels[1].brightness', 101],
    ['appliance.channels[1].currentTemperature', 4],
    ['heldback.channels[1].isOn', true],
  ])('refuses %s = %j', async (key, value) => {
    const { mock, sent } = await sending(key, value);

    await expect(sent).rejects.toThrow(key);
    expect(mock.commands).toEqual([]);
  });

  it.each([{}, { 'switch.isOn': undefined }])('refuses a command without a value', async (values) => {
    const mock = mockOf();
    mock.confirmCritical = false;
    const widget = await mock.reeve.connect();

    for (const deviceId of ['hall', 'lamp']) {
      await expect(
        widget.act(command(values as unknown as Record<string, CommandValue>, deviceId)),
      ).rejects.toThrow('At least one capability value is required');
    }
    expect(mock.commands).toEqual([]);
  });
});

describe('query', () => {
  it('answers with an empty history of the last 24 hours', async () => {
    const widget = await mockOf().reeve.connect();

    const answer = await widget.query({ kind: 'history', deviceId: 'hall', range: { toUtc: '2027-01-02T00:00:00.000Z' } });

    expect(answer).toEqual({
      fromUtc: '2027-01-01T00:00:00.000Z',
      toUtc: '2027-01-02T00:00:00.000Z',
      telemetry: [],
      stateEvents: [],
    });
  });

  it('asks the history of the test', async () => {
    const widget = await mockOf({
      history: ({ key }) => ({
        fromUtc: 'from',
        toUtc: 'to',
        telemetry: [
          {
            recordedAtUtc: 'at',
            metricName: key ?? '',
            unit: null,
            numericValue: 21,
            textValue: null,
            boolValue: null,
          },
        ],
        stateEvents: [{ occurredAtUtc: 'at', stateProperty: 'lock.locked', previousValue: null, newValue: 'true' }],
      }),
    }).reeve.connect();

    const answer = await widget.query({ kind: 'history', deviceId: 'hall', key: 'climate.temperature' });

    expect(answer.telemetry.map((sample) => sample.metricName)).toEqual(['climate.temperature']);
    expect(answer.stateEvents.map((event) => event.stateProperty)).toEqual(['lock.locked']);
  });

  it.each([0, -1, 1.5, NaN])('refuses the limit %s before anything else', async (limit) => {
    const widget = await mockOf({ manifest: { minSdkVersion: '1.20.0' } }).reeve.connect();

    await expect(widget.query({ kind: 'history', deviceId: 'attic', range: { limit } })).rejects.toThrow(
      'Malformed message',
    );
  });

  it('accepts a positive whole limit', async () => {
    const widget = await mockOf().reeve.connect();

    await expect(widget.query({ kind: 'history', deviceId: 'hall', range: { limit: 5000 } })).resolves.toBeDefined();
  });

  it.each([
    ['hall', { ...manifest, capabilities: ['realtime'] }, 'Capability not declared: history-query'],
    ['attic', manifest, 'Access denied: Device not bound to widget'],
    ['gone', manifest, 'Device not found: gone'],
  ])('refuses %s', async (deviceId, declared, message) => {
    const widget = await mockOf({ manifest: declared }).reeve.connect();

    await expect(widget.query({ kind: 'history', deviceId })).rejects.toThrow(message);
  });
});

describe('log', () => {
  it('keeps what the widget logged', async () => {
    const mock = mockOf();
    const widget = await mock.reeve.connect();

    widget.log('warn', 'No data');

    expect(mock.logs).toEqual([{ level: 'warn', message: 'No data' }]);
  });
});
