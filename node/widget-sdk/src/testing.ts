import type {
  CommandValue,
  DeviceCapability,
  DeviceCommand,
  DeviceRef,
  DeviceValue,
  DeviceView,
  HistoryAnswer,
  HistoryQuestion,
  LogLevel,
  Reeve,
  ReeveWidget,
  Snapshot,
  Stop,
} from './index';

/** The parts of the widget manifest that the mock reads. The whole manifest file can be passed. */
export interface MockManifest {
  minSdkVersion?: string;
  capabilities?: readonly string[];
  dataBindings?: readonly { name: string; type: string }[];
}

export type MockDevice = Partial<DeviceView> & Pick<DeviceView, 'id'>;

/** `values` are merged into the current ones; a value of `undefined` removes the key. */
export type MockDevicePatch = Partial<Omit<DeviceView, 'id' | 'values'>> & {
  values?: Readonly<Record<string, DeviceValue | undefined>>;
};

export interface MockOptions {
  manifest: MockManifest;
  config?: Readonly<Record<string, unknown>>;
  devices?: readonly MockDevice[];
  history?: (question: HistoryQuestion) => HistoryAnswer | Promise<HistoryAnswer>;
}

export interface MockCommand {
  deviceId: string;
  values: Readonly<Record<string, CommandValue>>;
}

export interface MockLog {
  level: LogLevel;
  message: string;
}

export interface MockReeve {
  /** What the widget gets: assign it to `window.reeve`. */
  readonly reeve: Reeve;
  readonly commands: readonly MockCommand[];
  readonly logs: readonly MockLog[];
  /** `false` is a resident who declines a critical command. */
  confirmCritical: boolean;
  update(id: string, patch: MockDevicePatch): void;
  remove(id: string): void;
  fail(id: string, message: string): void;
  disconnect(): void;
  reconnect(): void;
  /** The next commands reject with `message`, until this is called without one. */
  failCommands(message?: string): void;
}

interface Watcher {
  deviceId: string;
  listener: (snapshot: Snapshot<DeviceView>) => void;
  delivered: string;
  stopped: boolean;
}

const DAY_MS = 86_400_000;
const SEMANTIC_VERSION =
  /^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?(\+[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$/;
const CHANNEL_KEY = /^(.+)\[(\d+)\]\./;
const DECLINED = 'Not sent: the critical action was not confirmed.';

function copy<T>(value: T): T {
  return JSON.parse(JSON.stringify(value)) as T;
}

function deviceOf(device: MockDevice): DeviceView {
  return copy({
    name: device.id,
    roomId: null,
    roomName: null,
    type: 'Unknown',
    availability: 'Online' as const,
    silent: false,
    canControl: true,
    capabilities: [],
    values: {},
    ...device,
  });
}

function boundValues(type: string, value: unknown): unknown[] {
  switch (type) {
    case 'Device':
      return [value];
    case 'DeviceList':
      return Array.isArray(value) ? value : [];
    default:
      return [];
  }
}

function capabilityOf(
  device: DeviceView,
  key: string,
): Pick<DeviceCapability, 'controllable' | 'isCritical'> | undefined {
  const exact = device.capabilities.find((capability) => capability.key === key);
  if (exact) return exact;
  const [, root, number] = CHANNEL_KEY.exec(key) ?? [];
  const channels = device.capabilities.find((capability) => capability.key === root);
  const channel = channels?.channels?.find((candidate) => candidate.number === Number(number));
  return channels && channel && { controllable: channel.controllable, isCritical: channels.isCritical };
}

function emptyHistory({ range }: HistoryQuestion): HistoryAnswer {
  const toUtc = range?.toUtc ?? new Date().toISOString();
  const fromUtc = range?.fromUtc ?? new Date(Date.parse(toUtc) - DAY_MS).toISOString();
  return { fromUtc, toUtc, telemetry: [], stateEvents: [] };
}

/** A stand-in for `window.reeve` that refuses what Reeve refuses. */
export function createMockReeve(options: MockOptions): MockReeve {
  const { manifest, history = emptyHistory } = options;
  const config = copy(options.config ?? {});
  const capabilities = new Set(manifest.capabilities);
  const bound = new Set(
    (manifest.dataBindings ?? []).flatMap((binding) => boundValues(binding.type, config[binding.name])),
  );
  const devices = new Map((options.devices ?? []).map((device) => [device.id, deviceOf(device)]));
  const failures = new Map<string, string>();
  const watchers = new Set<Watcher>();
  const commands: MockCommand[] = [];
  const logs: MockLog[] = [];
  let stale = false;
  let commandFailure: string | undefined;

  const refusal = (capability: string, deviceId: string): string | undefined => {
    if (!capabilities.has(capability)) return `Capability not declared: ${capability}`;
    if (!bound.has(deviceId)) return 'Access denied: Device not bound to widget';
    return undefined;
  };

  const declined = (deviceId: string, keys: readonly string[]): string | undefined => {
    if (mock.confirmCritical) return undefined;
    const device = devices.get(deviceId);
    const critical = !device || keys.some((key) => capabilityOf(device, key)?.isCritical);
    return critical ? DECLINED : undefined;
  };

  const rejectedByServer = (deviceId: string, keys: readonly string[]): string | undefined => {
    const device = devices.get(deviceId);
    if (!device) return `Device not found: ${deviceId}`;
    if (!device.canControl) return `You may not control the device ${deviceId}`;
    if (device.capabilities.length === 0) return commandFailure;
    const key = keys.find((candidate) => !capabilityOf(device, candidate)?.controllable);
    return key === undefined ? commandFailure : `Not a controllable capability: ${key}`;
  };

  const snapshotOf = (deviceId: string): Snapshot<DeviceView> => {
    const message = failures.get(deviceId);
    if (message !== undefined) return { status: 'failed', message };
    const value = devices.get(deviceId);
    return value ? { status: 'ready', value, stale } : { status: 'missing' };
  };

  const deliver = (watcher: Watcher, snapshot: Snapshot<DeviceView>): void => {
    const next = JSON.stringify(snapshot);
    if (next === watcher.delivered) return;
    watcher.delivered = next;
    queueMicrotask(() => {
      if (!watcher.stopped) watcher.listener(JSON.parse(next) as Snapshot<DeviceView>);
    });
  };

  const report = (deviceId?: string): void => {
    for (const watcher of watchers) {
      if (deviceId === undefined || watcher.deviceId === deviceId) deliver(watcher, snapshotOf(watcher.deviceId));
    }
  };

  const known = (id: string): DeviceView => {
    const device = devices.get(id);
    if (!device) throw new Error(`The mock has no device with the id ${id}`);
    return device;
  };

  const watch = ({ id }: DeviceRef, listener: Watcher['listener']): Stop => {
    const watcher: Watcher = { deviceId: id, listener, delivered: '', stopped: false };
    const message = refusal('realtime', id);
    if (message === undefined) {
      watchers.add(watcher);
      deliver(watcher, { status: 'loading' });
      deliver(watcher, snapshotOf(id));
    } else {
      deliver(watcher, { status: 'failed', message });
    }
    return () => {
      watcher.stopped = true;
      watchers.delete(watcher);
    };
  };

  const query = async (question: HistoryQuestion): Promise<HistoryAnswer> => {
    const { deviceId } = question;
    const message = refusal('history-query', deviceId);
    if (message !== undefined) throw new Error(message);
    if (!devices.has(deviceId)) throw new Error(`Device not found: ${deviceId}`);
    return copy(await history(copy(question)));
  };

  const act = ({ deviceId, values }: DeviceCommand): Promise<void> => {
    const keys = Object.keys(values);
    const message =
      refusal('action-execute', deviceId) ?? declined(deviceId, keys) ?? rejectedByServer(deviceId, keys);
    if (message !== undefined) return Promise.reject(new Error(message));
    commands.push(copy({ deviceId, values }));
    return Promise.resolve();
  };

  const widget: ReeveWidget = {
    config,
    watch,
    query,
    act,
    log: (level, message) => {
      logs.push({ level, message });
    },
  };

  const mock: MockReeve = {
    reeve: {
      connect: <Config>() =>
        SEMANTIC_VERSION.test(manifest.minSdkVersion ?? '')
          ? Promise.resolve(widget as ReeveWidget<Config>)
          : Promise.reject(new Error('Declare "minSdkVersion" in the manifest')),
    },
    commands,
    logs,
    confirmCritical: true,
    update: (id, patch) => {
      const device = known(id);
      devices.set(id, copy({ ...device, ...patch, values: { ...device.values, ...patch.values } }) as DeviceView);
      failures.delete(id);
      report(id);
    },
    remove: (id) => {
      known(id);
      devices.delete(id);
      failures.delete(id);
      report(id);
    },
    fail: (id, message) => {
      known(id);
      failures.set(id, message);
      report(id);
    },
    disconnect: () => {
      stale = true;
      report();
    },
    reconnect: () => {
      stale = false;
      report();
    },
    failCommands: (message) => {
      commandFailure = message;
    },
  };
  return mock;
}
