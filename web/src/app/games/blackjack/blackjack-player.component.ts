import { Component, OnDestroy, computed, effect, inject, input, linkedSignal, signal } from '@angular/core';
import { RoomConnectionService } from '../../core/room-connection.service';
import { BlackjackSeatView, SeatNames, signedChips } from './blackjack-contracts';
import { BlackjackTableComponent } from './blackjack-table.component';
import { CardComponent } from './card.component';
import { HostMenuComponent } from './host-menu.component';

const ACTION_LABELS: Record<string, string> = { hit: 'Hit', stand: 'Stand', double: 'Double', split: 'Split' };

/**
 * One person's screen: the table on top, their own seat large at the bottom, and only the actions the
 * server says are legal. After a tap every action disables until the next view (or a rejection) arrives.
 */
@Component({
  selector: 'app-blackjack-player',
  imports: [BlackjackTableComponent, CardComponent, HostMenuComponent],
  template: `
    @if (isHost()) { <app-host-menu [view]="view().table" [names]="names()" [mySeat]="view().seat" /> }

    <app-blackjack-table [view]="view().table" [names]="names()" [highlightSeat]="view().seat" />

    @if (me(); as s) {
      <section class="mine panel" [class.turn]="actions().length > 0">
        <div class="head">
          <strong>{{ names()[s.seat] ?? 'You' }}</strong>
          <span class="stack">{{ s.stack.toLocaleString('en-US') }} chips</span>
        </div>

        @for (h of s.hands; track $index; let i = $index) {
          <div class="hand" [class.active]="isMyTurn() && i === view().table.currentHandIndex">
            <div class="cards">@for (c of h.cards; track $index) { <app-card [card]="c" /> }</div>
            <span class="total">{{ h.total }}</span>
          </div>
        }

        @if (myResult(); as r) { <p class="result">{{ r }}</p> }

        @if (canBet()) {
          <form class="bet-form" (submit)="placeBet($event)" novalidate>
            <div class="chips">
              @for (c of chips; track c) {
                <button type="button" [disabled]="pending() || c > s.stack" (click)="betAmount.set(c)">{{ c }}</button>
              }
            </div>
            <label for="bet">Bet</label>
            <input id="bet" type="number" inputmode="numeric" [min]="view().table.minBet" [max]="s.stack"
                   [value]="betAmount()" (input)="betAmount.set(+$any($event.target).value)" />
            <button type="submit" class="primary" [disabled]="pending()">Bet {{ betAmount() }}</button>
          </form>
        }

        @if (actions().length > 0) {
          <div class="actions">
            @for (a of actions(); track a) {
              <button type="button" [class.primary]="a === 'hit'" [disabled]="pending()" (click)="act(a)">{{ label(a) }}</button>
            }
          </div>
        } @else if (view().table.phase === 'playerTurns' && !s.sittingOut) {
          <p class="muted">Waiting for {{ names()[view().table.currentSeat ?? 0] ?? 'the next player' }}…</p>
        }
      </section>
    }

    @if (rooms.lastRejection(); as message) { <div class="toast" role="alert">{{ message }}</div> }
  `,
  styles: `
    :host { display: block; padding-bottom: 72px; }
    app-host-menu { margin-bottom: 8px; }
    .mine { border: 2px solid transparent; }
    .mine.turn { border-color: var(--accent); }
    .head { display: flex; justify-content: space-between; font-size: 1.15rem; }
    .stack { color: var(--accent); font-weight: 700; }
    .hand { display: flex; align-items: center; gap: 12px; margin: 8px 0; padding: 4px; border-radius: 8px; }
    .hand.active { background: rgb(242 181 68 / 18%); }
    .cards { display: flex; gap: 4px; flex-wrap: wrap; }
    .total { font-size: 1.8rem; font-weight: 800; }
    .result { font-size: 1.5rem; font-weight: 800; margin: 4px 0; }
    .chips { display: flex; gap: 8px; }
    .chips button { flex: 1; border-radius: 99px; }
    .actions { display: grid; grid-template-columns: repeat(auto-fit, minmax(110px, 1fr)); gap: 8px; }
    .actions button { min-height: 56px; font-size: 1.15rem; }
    .toast {
      position: fixed; left: 50%; bottom: 16px; transform: translateX(-50%); z-index: 10;
      background: #2a1d1b; color: var(--danger); padding: 10px 18px; border-radius: 99px;
    }
  `,
})
export class BlackjackPlayerComponent implements OnDestroy {
  readonly view = input.required<BlackjackSeatView>();
  readonly names = input<SeatNames>({});
  readonly isHost = input(false);

  protected readonly rooms = inject(RoomConnectionService);
  protected readonly chips = [10, 25, 100];
  private toastTimer: ReturnType<typeof setTimeout> | undefined;

  /** True between a tap and the next view or rejection — the UI half of double-tap protection. */
  protected readonly pending = linkedSignal({
    source: () => [this.view(), this.rooms.lastRejection()] as const,
    computation: () => false,
  });

  protected readonly me = computed(() => this.view().table.seats.find(s => s.seat === this.view().seat) ?? null);
  protected readonly actions = computed(() => this.view().legalActions.filter(a => a in ACTION_LABELS));
  protected readonly canBet = computed(() => this.view().legalActions.includes('placeBet'));
  protected readonly isMyTurn = computed(() => this.view().table.currentSeat === this.view().seat);
  protected readonly myResult = computed(() => {
    const r = this.view().table.lastResults?.[this.view().seat];
    return r === undefined ? null : signedChips(r);
  });
  protected readonly betAmount = linkedSignal(() => this.view().table.minBet);

  constructor() {
    effect(() => {
      if (!this.rooms.lastRejection()) return;
      clearTimeout(this.toastTimer);
      this.toastTimer = setTimeout(() => this.rooms.clearRejection(), 3500);
    });
  }

  ngOnDestroy(): void { clearTimeout(this.toastTimer); }

  protected label(action: string): string { return ACTION_LABELS[action] ?? action; }

  protected act(action: string): void {
    if (this.pending()) return;
    this.pending.set(true);
    void this.rooms.sendIntent({ type: action }).catch(() => this.pending.set(false));
  }

  protected placeBet(event: Event): void {
    event.preventDefault();
    if (this.pending()) return;
    this.pending.set(true);
    void this.rooms.sendIntent({ type: 'placeBet', amount: Math.floor(this.betAmount()) }).catch(() => this.pending.set(false));
  }
}
