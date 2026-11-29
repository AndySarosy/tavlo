import { HubConnection, HubConnectionState } from '@microsoft/signalr';

/** Test double for HubConnection: records invocations and lets tests raise server events. */
export class FakeHub {
  readonly handlers = new Map<string, (...args: unknown[]) => void>();
  readonly invoked: { method: string; args: unknown[] }[] = [];
  readonly results: Record<string, unknown> = {};
  readonly errors: Record<string, Error> = {};
  reconnected?: (connectionId?: string) => void;
  reconnecting?: (error?: Error) => void;
  closed?: (error?: Error) => void;
  state: HubConnectionState = HubConnectionState.Disconnected;

  on(event: string, handler: (...args: unknown[]) => void) { this.handlers.set(event, handler); }
  onreconnecting(h: (error?: Error) => void) { this.reconnecting = h; }
  onreconnected(h: (connectionId?: string) => void) { this.reconnected = h; }
  onclose(h: (error?: Error) => void) { this.closed = h; }
  async start() { this.state = HubConnectionState.Connected; }
  async stop() { this.state = HubConnectionState.Disconnected; }
  async invoke(method: string, ...args: unknown[]) {
    this.invoked.push({ method, args });
    if (this.errors[method]) throw this.errors[method];
    return this.results[method];
  }
  emit(event: string, ...args: unknown[]) { this.handlers.get(event)?.(...args); }

  asConnection(): HubConnection { return this as unknown as HubConnection; }
}
