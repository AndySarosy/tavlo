import { Injectable, InjectionToken, inject, signal } from '@angular/core';
import { HubConnection, HubConnectionBuilder, HubConnectionState } from '@microsoft/signalr';
import { Intent, JoinResult, LobbyView } from './contracts';
import { hubMessage } from './hub-message';
import { seatStorage } from './seat-storage';

export type ConnectionStatus = 'disconnected' | 'connecting' | 'connected' | 'reconnecting';

export const HUB_CONNECTION_FACTORY = new InjectionToken<() => HubConnection>('HUB_CONNECTION_FACTORY', {
  providedIn: 'root',
  factory: () => () => new HubConnectionBuilder().withUrl('/hubs/game').withAutomaticReconnect().build(),
});

/** Hub messages that mean the stored seat can never be reclaimed, so its token should be forgotten. */
const SEAT_GONE = new Set(['Seat not found', 'Room not found']);

/** Hub methods that attach this connection to a room themselves, so they never trigger a re-attach first. */
const ATTACH_METHODS = new Set(['CreateRoom', 'JoinRoom', 'Rejoin', 'RegisterTableScreen']);

/**
 * The one connection to the game hub. Server events land in signals; methods invoke hub calls.
 *
 * Recovery: SignalR's automatic reconnect gives up after about 45 seconds, which a sleeping phone easily
 * outlasts. When the connection is closed and this browser holds a seat (or is a table screen), the next
 * hub call, the page becoming visible again, or `reconnect()` starts a fresh connection and re-attaches
 * (Rejoin / RegisterTableScreen) before doing anything else.
 */
@Injectable({ providedIn: 'root' })
export class RoomConnectionService {
  private readonly conn = inject(HUB_CONNECTION_FACTORY)();
  private tableCode: string | null = null;
  private viewVersion: number | null = null;
  private reattaching: Promise<void> | null = null;

  private readonly _lobby = signal<LobbyView | null>(null);
  private readonly _view = signal<unknown | null>(null);
  private readonly _tableView = signal<unknown | null>(null);
  private readonly _lastRejection = signal<string | null>(null);
  private readonly _rejections = signal(0);
  private readonly _status = signal<ConnectionStatus>('disconnected');
  private readonly _joined = signal<JoinResult | null>(null);
  private readonly _kicked = signal<string | null>(null);

  readonly lobby = this._lobby.asReadonly();
  readonly view = this._view.asReadonly();
  readonly tableView = this._tableView.asReadonly();
  /** The message to show for the latest rejection; cleared when the next intent is sent. */
  readonly lastRejection = this._lastRejection.asReadonly();
  /** Counts rejections (from the hub or a failed send). Unlike lastRejection, it never goes back. */
  readonly rejections = this._rejections.asReadonly();
  readonly status = this._status.asReadonly();
  /** This browser's seat, once created, joined or rejoined. */
  readonly joined = this._joined.asReadonly();
  readonly kicked = this._kicked.asReadonly();

  constructor() {
    this.conn.on('lobby', (v: LobbyView) => this._lobby.set(v));
    this.conn.on('view', (v: unknown, version?: number) => {
      this._view.set(v);
      if (typeof version === 'number') this.viewVersion = version;
    });
    this.conn.on('tableView', (v: unknown) => this._tableView.set(v));
    this.conn.on('rejected', (message: string) => this.reject(message));
    this.conn.on('kicked', (message: string) => {
      const code = this._joined()?.roomCode;
      if (code) seatStorage.clear(code);
      this._joined.set(null);
      this._view.set(null);
      this._kicked.set(message);
    });
    this.conn.onreconnecting(() => this._status.set('reconnecting'));
    this.conn.onreconnected(() => {
      this._status.set('connected');
      const seat = this._joined();
      if (seat) this.rejoin(seat.roomCode).catch(() => {});
      else if (this.tableCode) this.registerTableScreen(this.tableCode).catch(() => {});
    });
    this.conn.onclose(() => this._status.set('disconnected'));

    if (typeof document !== 'undefined') {
      document.addEventListener('visibilitychange', () => {
        if (document.visibilityState !== 'hidden') void this.reconnect().catch(() => {});
      });
    }
  }

  async createRoom(displayName: string): Promise<JoinResult> {
    return this.adopt(await this.call<JoinResult>('CreateRoom', displayName.trim()));
  }

  async joinRoom(code: string, displayName: string): Promise<JoinResult> {
    return this.adopt(await this.call<JoinResult>('JoinRoom', normalize(code), displayName.trim()));
  }

  /** Reclaims this browser's seat in `code` with its stored token. Null when there is no token. */
  async rejoin(code: string): Promise<JoinResult | null> {
    const room = normalize(code);
    const token = seatStorage.load(room);
    if (!token) return null;
    try {
      return this.adopt(await this.call<JoinResult>('Rejoin', room, token));
    } catch (e) {
      const message = hubMessage(e);
      if (SEAT_GONE.has(message)) seatStorage.clear(room);   // keep it through network failures
      throw new Error(message);
    }
  }

  async registerTableScreen(code: string): Promise<void> {
    const room = normalize(code);
    this.tableCode = room;
    this.resetRoomState(room);
    await this.call('RegisterTableScreen', room);
  }

  /** Re-attaches after the connection was closed. Does nothing while connected or with no seat to return to. */
  reconnect(): Promise<void> {
    if (this.conn.state !== HubConnectionState.Disconnected || !this.hasPlace()) return Promise.resolve();
    return this.reattach();
  }

  startGame(gameType: 'blackjack'): Promise<void> {
    return this.call('StartGame', gameType);
  }

  async sendIntent(intent: Intent): Promise<void> {
    this._lastRejection.set(null);
    const payload = this.viewVersion === null ? intent : { ...intent, expectedVersion: this.viewVersion };
    try {
      await this.call('SendIntent', payload);
    } catch (e) {
      this.reject(hubMessage(e));
      throw e;
    }
  }

  kick(seat: number): Promise<void> {
    return this.call('Kick', seat);
  }

  clearRejection(): void {
    this._lastRejection.set(null);
  }

  private reject(message: string): void {
    this._lastRejection.set(message);
    this._rejections.update(n => n + 1);
  }

  private hasPlace(): boolean {
    return this._joined() !== null || this.tableCode !== null;
  }

  private async call<T = void>(method: string, ...args: unknown[]): Promise<T> {
    try {
      if (!ATTACH_METHODS.has(method) && this.conn.state === HubConnectionState.Disconnected && this.hasPlace()) {
        await this.reattach();
      } else {
        await this.ensureConnected();
      }
      return await this.conn.invoke<T>(method, ...args);
    } catch (e) {
      throw new Error(hubMessage(e));
    }
  }

  /** Starts a fresh connection and puts it back in this browser's seat or table-screen slot. Shared by concurrent callers. */
  private reattach(): Promise<void> {
    this.reattaching ??= (async () => {
      try {
        const seat = this._joined();
        if (seat) await this.rejoin(seat.roomCode);
        else if (this.tableCode) await this.registerTableScreen(this.tableCode);
      } finally {
        this.reattaching = null;
      }
    })();
    return this.reattaching;
  }

  private async ensureConnected(): Promise<void> {
    if (this.conn.state !== HubConnectionState.Disconnected) return;
    this._status.set('connecting');
    try {
      await this.conn.start();
      this._status.set('connected');
    } catch (e) {
      this._status.set('disconnected');
      throw e;
    }
  }

  private adopt(result: JoinResult): JoinResult {
    this.resetRoomState(result.roomCode);
    this.tableCode = null;
    seatStorage.save(result.roomCode, result.seatToken);
    this._kicked.set(null);
    this._joined.set(result);
    return result;
  }

  /** Clears views left over from a different room. */
  private resetRoomState(code: string): void {
    if (this._lobby()?.roomCode === code) return;
    this._lobby.set(null);
    this._view.set(null);
    this._tableView.set(null);
    this._lastRejection.set(null);
    this.viewVersion = null;
  }
}

function normalize(code: string): string {
  return code.trim().toUpperCase();
}
