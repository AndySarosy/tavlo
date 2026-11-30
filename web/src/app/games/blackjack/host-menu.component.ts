import { Component, computed, inject, input, signal } from '@angular/core';
import { RoomConnectionService } from '../../core/room-connection.service';
import { BlackjackTableView, SeatNames } from './blackjack-contracts';

/**
 * Host controls, kept small: Next round and Rebuy appear as buttons only when they apply; removing a
 * player sits behind a quiet "Remove a player…" link, with a confirmation per player.
 */
@Component({
  selector: 'app-host-menu',
  template: `
    @if (view().phase === 'settled' || broke().length > 0) {
      <div class="row">
        @if (view().phase === 'settled') {
          <button class="primary" (click)="nextRound()">Next round</button>
        }
        @for (s of broke(); track s.seat) {
          <button (click)="rebuy(s.seat)">Rebuy {{ names()[s.seat] ?? 'Seat ' + s.seat }}</button>
        }
      </div>
    }
    @if (others().length > 0) {
      <button class="link" (click)="kicking.set(!kicking())" [attr.aria-expanded]="kicking()">
        {{ kicking() ? 'Done' : 'Remove a player…' }}
      </button>
      @if (kicking()) {
        <div class="kick panel">
          @for (s of others(); track s.seat) {
            @if (confirmKick() === s.seat) {
              <div class="confirm">
                <span>Remove {{ names()[s.seat] }}?</span>
                <button class="danger" (click)="kick(s.seat)">Yes, remove</button>
                <button (click)="confirmKick.set(null)">Cancel</button>
              </div>
            } @else {
              <button (click)="confirmKick.set(s.seat)">Kick {{ names()[s.seat] ?? 'Seat ' + s.seat }}</button>
            }
          }
        </div>
      }
    }
  `,
  styles: `
    :host { display: block; }
    .row { display: flex; flex-wrap: wrap; gap: 8px; }
    .row button { margin-top: 0; flex: 1; }
    .link {
      min-height: 32px; margin: 4px 0 0; padding: 4px 0; border: none;
      font-weight: 600; font-size: 0.85rem; color: var(--muted); text-decoration: underline;
    }
    .kick { display: flex; flex-direction: column; gap: 4px; margin: 4px 0 8px; padding: 8px 12px; }
    .kick button { margin-top: 4px; }
    .confirm { display: flex; flex-wrap: wrap; gap: 6px; align-items: center; }
    .danger { border-color: var(--danger); color: var(--danger); }
  `,
})
export class HostMenuComponent {
  readonly view = input.required<BlackjackTableView>();
  readonly names = input<SeatNames>({});
  readonly mySeat = input.required<number>();

  private readonly rooms = inject(RoomConnectionService);
  protected readonly kicking = signal(false);
  protected readonly confirmKick = signal<number | null>(null);

  protected readonly broke = computed(() => {
    const v = this.view();
    const canRebuy = v.phase === 'settled' || v.phase === 'betting';
    return canRebuy ? v.seats.filter(s => s.stack < v.minBet && (v.phase === 'settled' || s.bet === 0)) : [];
  });
  protected readonly others = computed(() => this.view().seats.filter(s => s.seat !== this.mySeat()));

  protected nextRound(): void { void this.rooms.sendIntent({ type: 'nextRound' }).catch(() => {}); }
  protected rebuy(seat: number): void { void this.rooms.sendIntent({ type: 'rebuy', target: seat }).catch(() => {}); }
  protected kick(seat: number): void {
    this.confirmKick.set(null);
    this.kicking.set(false);
    void this.rooms.kick(seat).catch(() => {});
  }
}
