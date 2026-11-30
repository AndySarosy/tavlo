import { Component, OnDestroy, OnInit, PendingTasks, computed, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import QRCode from 'qrcode';
import { RoomConnectionService } from '../../core/room-connection.service';
import { hubMessage } from '../../core/hub-message';
import { requestWakeLock } from '../../core/wake-lock';
import { FullscreenButtonComponent } from '../../core/fullscreen-button.component';
import { BlackjackPlayerComponent } from '../../games/blackjack/blackjack-player.component';
import { BlackjackTableComponent } from '../../games/blackjack/blackjack-table.component';
import { BlackjackSeatView, BlackjackTableView, SeatNames } from '../../games/blackjack/blackjack-contracts';

/** The join URL encoded in the QR code. */
export function joinUrl(code: string, origin = location.origin): string {
  return `${origin}/r/${code}`;
}

/** /room/:code — lobby before the game starts, the game afterwards. `?table=1` makes this a table screen. */
@Component({
  selector: 'app-lobby',
  imports: [BlackjackPlayerComponent, BlackjackTableComponent, FullscreenButtonComponent],
  template: `
    <main class="page">
      <app-fullscreen />
      @if (kicked()) {
        <section class="panel narrow">
          <p class="error">{{ kicked() }}</p>
          <a href="/">Back to start</a>
        </section>
      } @else if (problem()) {
        <section class="panel narrow">
          <p class="error">{{ problem() }}</p>
          <a [href]="'/r/' + roomCode()">Join this room</a>
        </section>
      } @else if (!lobby()?.gameStarted) {
        <section class="lobby">
          <div class="join-info">
            <p class="eyebrow">Room code</p>
            <p class="room-code big">{{ roomCode() }}</p>
            @if (qr()) { <img class="qr" [src]="qr()" alt="QR code to join this room" width="220" height="220" /> }
            <p class="muted">Scan, or go to <strong>{{ origin }}</strong> and enter the code.</p>
            <app-fullscreen hint />
          </div>

          <div class="panel">
            <h2>Players ({{ lobby()?.seats?.length ?? 0 }}/8)</h2>
            <ul class="seats">
              @for (s of lobby()?.seats ?? []; track s.seat) {
                <li>
                  <span class="dot" [class.on]="s.connected" [attr.aria-label]="s.connected ? 'connected' : 'disconnected'"></span>
                  {{ s.name }} @if (s.isHost) { <span class="tag">host</span> }
                  @if (s.seat === me()?.seat) { <span class="tag">you</span> }
                </li>
              }
            </ul>
            @if (me()?.isHost) {
              <button class="primary" [disabled]="(lobby()?.seats?.length ?? 0) < 2 || starting()" (click)="start()">
                Start blackjack
              </button>
              @if ((lobby()?.seats?.length ?? 0) < 2) { <p class="muted">Waiting for at least one more player.</p> }
            } @else if (!isTable()) {
              <p class="muted">Waiting for the host to start.</p>
            }
            @if (startError()) { <p class="error" role="alert">{{ startError() }}</p> }
          </div>
        </section>
      } @else if (isTable()) {
        @if (tableView(); as tv) {
          <p class="eyebrow">Room {{ roomCode() }}</p>
          <app-blackjack-table [view]="tv" [names]="names()" large />
        }
      } @else if (seatView(); as v) {
        <app-blackjack-player [view]="v" [names]="names()" [isHost]="!!me()?.isHost" />
      } @else {
        <p class="muted">Loading the table…</p>
      }
      @if (status() === 'reconnecting' || status() === 'connecting') {
        <p class="banner">Reconnecting…</p>
      } @else if (status() === 'disconnected' && (me() || isTable())) {
        <p class="banner">Connection lost. <button type="button" (click)="reconnect()">Reconnect</button></p>
      }
    </main>
  `,
})
export class LobbyComponent implements OnInit, OnDestroy {
  readonly code = input.required<string>();
  /** Query parameter: "1" for a table screen. */
  readonly table = input<string | undefined>();

  private readonly rooms = inject(RoomConnectionService);
  private readonly router = inject(Router);
  private readonly tasks = inject(PendingTasks);
  private releaseWakeLock: (() => void) | null = null;

  protected readonly origin = location.origin;
  protected readonly lobby = this.rooms.lobby;
  protected readonly me = this.rooms.joined;
  protected readonly kicked = this.rooms.kicked;
  protected readonly status = this.rooms.status;
  protected readonly qr = signal<string | null>(null);
  protected readonly problem = signal<string | null>(null);
  protected readonly startError = signal<string | null>(null);
  protected readonly starting = signal(false);
  protected readonly roomCode = computed(() => this.code().trim().toUpperCase());
  protected readonly isTable = computed(() => this.table() === '1');
  protected readonly names = computed<SeatNames>(() =>
    Object.fromEntries((this.lobby()?.seats ?? []).map(s => [s.seat, s.name])));
  protected readonly seatView = computed(() => this.rooms.view() as BlackjackSeatView | null);
  protected readonly tableView = computed(() => this.rooms.tableView() as BlackjackTableView | null);

  ngOnInit(): void {
    const code = this.roomCode();
    void QRCode.toDataURL(joinUrl(code), { margin: 1, width: 220 }).then(url => this.qr.set(url)).catch(() => {});
    void requestWakeLock().then(release => (this.releaseWakeLock = release));

    void this.tasks.run(async () => {
      try {
        if (this.isTable()) {
          await this.rooms.registerTableScreen(code);
        } else if (this.rooms.joined()?.roomCode !== code) {
          if (!(await this.rooms.rejoin(code))) await this.router.navigate(['/r', code]);
        }
      } catch (e) {
        this.problem.set(hubMessage(e));
      }
    });
  }

  ngOnDestroy(): void {
    this.releaseWakeLock?.();
  }

  protected reconnect(): void {
    void this.tasks.run(() => this.rooms.reconnect().catch(() => {}));
  }

  protected start(): void {
    this.starting.set(true);
    this.startError.set(null);
    void this.tasks.run(async () => {
      try { await this.rooms.startGame('blackjack'); }
      catch (e) { this.startError.set(hubMessage(e)); }
      finally { this.starting.set(false); }
    });
  }
}
