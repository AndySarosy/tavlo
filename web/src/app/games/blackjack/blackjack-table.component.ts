import { Component, booleanAttribute, input } from '@angular/core';
import { CardComponent } from './card.component';
import { BlackjackTableView, SeatNames, signedChips } from './blackjack-contracts';

/**
 * Public table: dealer row and every seat. Used compact on player screens and large on the table screen.
 * Shows only public information — the hole card arrives from the server as "??".
 */
@Component({
  selector: 'app-blackjack-table',
  imports: [CardComponent],
  template: `
    <section class="dealer" [class.large]="large()">
      <h2>Dealer @if (view().dealerTotal !== null) { <span class="total">{{ view().dealerTotal }}</span> }</h2>
      <div class="cards">
        @for (c of view().dealerCards; track $index) { <app-card [card]="c" [small]="!large()" /> }
        @if (view().phase === 'betting') { <p class="muted">Place your bets</p> }
      </div>
    </section>

    <section class="seats-row" [class.large]="large()">
      @for (s of view().seats; track s.seat) {
        <div class="seat" [class.current]="s.seat === view().currentSeat" [class.out]="s.sittingOut" [class.mine]="s.seat === highlightSeat()">
          <div class="who">
            <strong>{{ names()[s.seat] ?? 'Seat ' + s.seat }}</strong>
            <span class="stack">{{ s.stack.toLocaleString('en-US') }}</span>
          </div>
          @if (s.sittingOut) {
            <p class="muted">Joins next round</p>
          } @else if (s.hands.length === 0) {
            <p class="muted">{{ s.bet > 0 ? 'Bet ' + s.bet : (view().phase === 'betting' ? 'Betting…' : 'Not playing') }}</p>
          }
          @for (h of s.hands; track $index; let i = $index) {
            <div class="hand" [class.active]="s.seat === view().currentSeat && i === view().currentHandIndex">
              <div class="cards">@for (c of h.cards; track $index) { <app-card [card]="c" small /> }</div>
              <span class="meta">{{ h.total }} · bet {{ h.bet }}</span>
            </div>
          }
          @if (view().lastResults; as r) {
            @if (r[s.seat] !== undefined) {
              <span class="result" [class.win]="r[s.seat] > 0" [class.loss]="r[s.seat] < 0">{{ signed(r[s.seat]) }}</span>
            }
          }
        </div>
      }
    </section>
  `,
  styles: `
    :host { display: block; }
    h2 { font-size: 1rem; margin: 0 0 6px; color: var(--muted); }
    .total { color: var(--ink); margin-left: 6px; }
    .dealer { text-align: center; margin-bottom: 12px; }
    .cards { display: flex; gap: 4px; justify-content: center; flex-wrap: wrap; min-height: 60px; align-items: center; }
    .seats-row { display: grid; gap: 8px; grid-template-columns: repeat(auto-fill, minmax(140px, 1fr)); }
    .seat { background: var(--panel); border-radius: var(--radius); padding: 8px; border: 2px solid transparent; }
    .seat.current { border-color: var(--accent); }
    .seat.out { opacity: 0.6; }
    .who { display: flex; justify-content: space-between; gap: 6px; margin-bottom: 4px; }
    .who strong { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .stack { color: var(--accent); font-weight: 700; }
    .hand { padding: 2px; border-radius: 6px; }
    .hand.active { background: rgb(242 181 68 / 18%); }
    .hand .cards { justify-content: flex-start; min-height: 0; }
    .meta { font-size: 0.85rem; color: var(--muted); }
    .result { display: inline-block; margin-top: 4px; font-weight: 800; }
    .win { color: #6ee787; }
    .loss { color: var(--danger); }
    .muted { margin: 4px 0; font-size: 0.9rem; }
    .large h2 { font-size: 1.6rem; }
    .large .total { font-size: 2rem; }
    .seats-row.large { grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); font-size: 1.3rem; }
  `,
})
export class BlackjackTableComponent {
  readonly view = input.required<BlackjackTableView>();
  readonly names = input<SeatNames>({});
  /** Big type for the shared table screen. */
  readonly large = input(false, { transform: booleanAttribute });
  /** The viewer's own seat, outlined subtly. */
  readonly highlightSeat = input<number | null>(null);

  protected readonly signed = signedChips;
}
