import { once } from 'node:events';
import { createServer, type AddressInfo } from 'node:net';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { WebSocketServer, type WebSocket } from 'ws';
import { WorkloadSessionClient } from '../src/session/WorkloadSessionClient.js';
import type { WorkloadSessionClientOptions } from '../src/session/WorkloadSessionClient.js';
import { SessionProtocol } from '../src/session/SessionProtocol.js';
import { MockGatewayFactory, waitFor } from './helpers/mockGateway.js';

const cleanups: Array<() => Promise<void> | void> = [];

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'performance'] });
});

afterEach(async () => {
  for (const cleanup of cleanups.splice(0).reverse()) await cleanup();
  vi.useRealTimers();
});

interface Observed {
  connectFailures: unknown[];
  faults: unknown[];
  attempts: number[];
  established: number;
}

function start(overrides: Partial<WorkloadSessionClientOptions>): Observed {
  const observed: Observed = { connectFailures: [], faults: [], attempts: [], established: 0 };
  const client = new WorkloadSessionClient({
    gatewayUrl: 'ws://mock/ws/workloads/inst-1',
    token: 'rwt_test',
    instanceId: 'inst-1',
    appVersion: '1.2.3',
    specHash: 'spec-hash',
    owner: {
      buildSnapshot: () => ({ devices: [], states: [] }),
      handleCommand: (command) => ({ correlationId: command.correlationId, success: true }),
    },
    observer: {
      onConnectFailed: (error) => observed.connectFailures.push(error),
      onSessionFaulted: (error) => observed.faults.push(error),
      onReconnectScheduled: (attempt) => observed.attempts.push(attempt),
      onSessionEstablished: () => observed.established++,
    },
    delay: () => Promise.resolve(),
    heartbeatDelay: (_ms, signal) =>
      new Promise((_resolve, reject) => {
        signal.addEventListener('abort', () => reject(new Error('aborted')), { once: true });
      }),
    ...overrides,
  });
  client.start();
  cleanups.push(() => client.stop());
  return observed;
}

function urlOf(server: { address(): unknown }): string {
  return `ws://127.0.0.1:${(server.address() as AddressInfo).port}`;
}

describe('a server that stops answering', () => {
  it('gives a connect that hangs up after 5 seconds and tries again', async () => {
    const server = createServer((socket) => socket.on('error', () => undefined).resume());
    server.listen(0, '127.0.0.1');
    await once(server, 'listening');
    cleanups.push(() => new Promise<void>((resolve) => server.close(() => resolve())));
    const connected = once(server, 'connection');
    const observed = start({ gatewayUrl: urlOf(server) });
    await connected;

    await vi.advanceTimersByTimeAsync(4_999);
    expect(observed.connectFailures).toEqual([]);
    const retried = once(server, 'connection');
    await vi.advanceTimersByTimeAsync(1);

    await retried;
    expect(observed.connectFailures).toEqual([new Error('No answer within 5 seconds.')]);
  });

  it.each([
    [25, 60],
    [45, 90],
  ])('reconnects without a close when a server with a %d s heartbeat is silent for %d s', async (heartbeatSeconds, limit) => {
    const factory = new MockGatewayFactory({
      serverProtocol: { version: '1', minSupported: '1' },
      heartbeatSeconds,
      ackDataPlane: false,
    });
    const observed = start({ transportFactory: factory });
    await waitFor(() => observed.established === 1 && vi.getTimerCount() === 1);
    const silent = factory.current!;
    const close = vi.spyOn(silent, 'close');

    await vi.advanceTimersByTimeAsync(limit * 1000 - 1);
    expect(factory.connections).toHaveLength(1);
    await vi.advanceTimersByTimeAsync(1);

    await waitFor(() => observed.established === 2);
    expect(close).not.toHaveBeenCalled();
    expect(observed.faults).toEqual([new Error(`The server was silent for ${limit} seconds.`)]);
    expect(observed.attempts).toEqual([1]);
  });

  it('terminates the socket of a silent server', async () => {
    const server = new WebSocketServer({ port: 0, host: '127.0.0.1' });
    await once(server, 'listening');
    cleanups.push(() => new Promise<void>((resolve) => server.close(() => resolve())));
    const connected = once(server, 'connection');
    const observed = start({ gatewayUrl: urlOf(server) });
    const [socket] = (await connected) as [WebSocket];
    await once(socket, 'message');
    const ack = SessionProtocol.createHelloAck({ protocol: { version: '1', minSupported: '1' }, heartbeatSeconds: 25 });
    socket.send(SessionProtocol.serialize(ack));
    await once(socket, 'message');
    await waitFor(() => observed.established === 1 && vi.getTimerCount() === 1);

    const closed = once(socket, 'close');
    const reconnected = once(server, 'connection');
    await vi.advanceTimersByTimeAsync(60_000);

    expect((await closed)[0]).toBe(1006);
    await reconnected;
  });

  it('keeps the session of a server that only sends heartbeats', async () => {
    const factory = new MockGatewayFactory({
      serverProtocol: { version: '1', minSupported: '1' },
      heartbeatSeconds: 25,
      ackDataPlane: false,
    });
    const observed = start({ transportFactory: factory });
    await waitFor(() => observed.established === 1 && vi.getTimerCount() === 1);

    for (let beat = 0; beat < 10; beat++) {
      await vi.advanceTimersByTimeAsync(25_000);
      factory.current!.serverHeartbeat();
    }

    expect(factory.connections).toHaveLength(1);
    expect(observed.attempts).toEqual([]);
  });
});
