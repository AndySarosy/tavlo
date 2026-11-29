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

/** The one connection to the game hub. Server events land in signals; methods invoke hub calls. */
@Injectable({ providedIn: 'root' })
export class RoomConnectionService {
  private readonly conn = inject(HUB_CONNECTION_FACTORY)();
  private tableCode: string | null = null;

  private readonly _lobby = signal<LobbyView | null>(null);
  private readonly _view = signal<unknown | null>(null);
  private readonly _tableView = signal<unknown | null>(null);
  private readonly _lastRejection = signal<string | null>(null);
  private readonly _status = signal<ConnectionStatus>('disconnected');
  private readonly _joined = signal<JoinResult | null>(null);
  private readonly _kicked = signal<string | null>(null);

  readonly lobby = this._lobby.asReadonly();
  readonly view = this._view.asReadonly();
  readonly tableView = this._tableView.asReadonly();
  readonly lastRejection = this._lastRejection.asReadonly();
  readonly status = this._status.asReadonly();
  /** This browser's seat, once created, joined or rejoined. */
  readonly joined = this._joined.asReadonly();
  readonly kicked = this._kicked.asReadonly();

  constructor() {
    this.conn.on('lobby', (v: LobbyView) => this._lobby.set(v));
    this.conn.on('view', (v: unknown) => this._view.set(v));
    this.conn.on('tableView', (v: unknown) => this._tableView.set(v));
    this.conn.on('rejected', (message: string) => this._lastRejection.set(message));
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
      seatStorage.clear(room);
      throw e;
    }
  }

  async registerTableScreen(code: string): Promise<void> {
    const room = normalize(code);
    this.tableCode = room;
    this.resetRoomState(room);
    await this.call('RegisterTableScreen', room);
  }

  startGame(gameType: 'blackjack'): Promise<void> {
    return this.call('StartGame', gameType);
  }

  sendIntent(intent: Intent): Promise<void> {
    this._lastRejection.set(null);
    return this.call('SendIntent', intent);
  }

  kick(seat: number): Promise<void> {
    return this.call('Kick', seat);
  }

  clearRejection(): void {
    this._lastRejection.set(null);
  }

  private async call<T = void>(method: string, ...args: unknown[]): Promise<T> {
    try {
      await this.ensureConnected();
      return await this.conn.invoke<T>(method, ...args);
    } catch (e) {
      throw new Error(hubMessage(e));
    }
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
  }
}

function normalize(code: string): string {
  return code.trim().toUpperCase();
}
