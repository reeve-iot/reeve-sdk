export type Stop = () => void;
export type LogLevel = 'debug' | 'info' | 'warn' | 'error';

/** `stale`: the connection to Reeve is down and the value is the last known one. */
export type Snapshot<T> =
  | { status: 'loading' }
  | { status: 'ready'; value: T; stale: boolean }
  | { status: 'missing' }
  | { status: 'failed'; message: string };

export interface DeviceRef {
  kind: 'device';
  id: string;
}

export interface DeviceColor {
  red: number;
  green: number;
  blue: number;
}

export type DeviceValue = boolean | number | string | DeviceColor;
export type CommandValue = DeviceValue | readonly string[];
/** New kinds may appear in any release. */
export type CapabilityKind =
  | 'Toggle'
  | 'Number'
  | 'Enum'
  | 'OpenEnum'
  | 'Text'
  | 'Color'
  | 'TokenSet'
  | 'Channel';

export interface DeviceChannel {
  number: number;
  label: string;
  controllable: boolean;
}

export interface DeviceCapability {
  key: string;
  kind: CapabilityKind;
  label: string;
  controllable: boolean;
  /** Reeve asks the resident before it sends a command to this capability. */
  isCritical: boolean;
  unit?: string | null;
  min?: number | null;
  max?: number | null;
  step?: number | null;
  allowedTokens?: readonly string[] | null;
  /**
   * Only for the kind `Channel`. The value of channel 1 of `switch.channels` is `values['switch.channels[1].isOn']`.
   * A channel can also have other members in `values`, such as `brightness`.
   */
  channels?: readonly DeviceChannel[] | null;
}

export interface DeviceView {
  id: string;
  name: string;
  roomId: string | null;
  roomName: string | null;
  /** For example `Light`. New types may appear in any release. */
  type: string;
  availability: 'Online' | 'Offline' | 'Unknown';
  /** A sensor that should have reported by now and has not. */
  silent: boolean;
  /** Whether the person looking at the dashboard may control the device. */
  canControl: boolean;
  /** May be empty while the device is offline. */
  capabilities: readonly DeviceCapability[];
  /**
   * By capability key. A capability without a value is not there, and a `TokenSet` never has an entry. May be empty
   * while the device is offline.
   */
  values: Readonly<Record<string, DeviceValue | undefined>>;
}

export interface DeviceCommand {
  kind: 'deviceCommand';
  deviceId: string;
  values: Readonly<Record<string, CommandValue>>;
}

/**
 * `key` narrows `telemetry` only, and without it every metric is there; `stateEvents` has every property. Default: the
 * last 24 hours and 200 entries in each list. `limit` counts for each list, at most 1000, and the newest win.
 */
export interface HistoryQuestion {
  kind: 'history';
  deviceId: string;
  key?: string;
  range?: { fromUtc?: string; toUtc?: string; limit?: number };
}

export interface HistorySample {
  recordedAtUtc: string;
  metricName: string;
  unit: string | null;
  numericValue: number | null;
  textValue: string | null;
  boolValue: boolean | null;
}

export interface HistoryEvent {
  occurredAtUtc: string;
  stateProperty: string;
  previousValue: string | null;
  newValue: string | null;
}

/** Both lists run from old to new. */
export interface HistoryAnswer {
  fromUtc: string;
  toUtc: string;
  telemetry: readonly HistorySample[];
  stateEvents: readonly HistoryEvent[];
}

export interface ReeveWidget<Config = Record<string, unknown>> {
  /** The settings, with the bound device ids merged in by binding name. */
  readonly config: Config;
  /**
   * Needs the capability `realtime`. Never calls the listener before it returns. The first snapshot may already be
   * `ready`, and a `ready` one comes only when something in the view or `stale` changed. A sensor is `loading` until
   * Reeve knows whether it reports.
   */
  watch(ref: DeviceRef, listener: (snapshot: Snapshot<DeviceView>) => void): Stop;
  /** Needs `history-query`. */
  query(question: HistoryQuestion): Promise<HistoryAnswer>;
  /** Needs `action-execute`. Resolves when the command is sent; the new value arrives through `watch`. */
  act(action: DeviceCommand): Promise<void>;
  log(level: LogLevel, message: string): void;
}

export interface Reeve {
  /** Rejects when the manifest does not declare `minSdkVersion`. */
  connect<Config = Record<string, unknown>>(): Promise<ReeveWidget<Config>>;
}

declare global {
  /** `reeve` is not there on a Reeve that provides an SDK older than 1.20.0. */
  interface Window {
    reeve?: Reeve;
  }
}
