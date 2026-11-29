import { Component, computed, inject, input, signal } from '@angular/core';
import { RoomConnectionService } from '../../core/room-connection.service';
import { BlackjackTableView, SeatNames } from './blackjack-contracts';

/** Host controls behind a "Host" button: next round, rebuy for broke players, kick with confirmation. */
@Component({
  selector: 'app-host-menu',
  template: `
    <button class="toggle" (click)="open.set(!open())" [attr.aria-expanded]="open()">Host</button>
    @if (open()) {
      <div class="menu panel">
        @if (view().phase === 'settled') {
          <button class="primary" (click)="nextRound()">Next round</button>
        }
        @for (s of broke(); track s.seat) {
          <button (click)="rebuy(s.seat)">Rebuy {{ names()[s.seat] ?? 'Seat ' + s.seat }}</button>
        }
        <h3>Remove a player</h3>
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
        } @empty { <p class="muted">No one else is seated.</p> }
      </div>
    }
  `,
  styles: `
    :host { display: block; }
    .toggle { margin-top: 0; }
    .menu { display: flex; flex-direction: column; gap: 4px; }
    .menu button { margin-top: 4px; }
    h3 { font-size: 0.95rem; margin: 12px 0 0; color: var(--muted); }
    .confirm { display: flex; flex-wrap: wrap; gap: 6px; align-items: center; }
    .danger { border-color: var(--danger); color: var(--danger); }
  `,
})
export class HostMenuComponent {
  readonly view = input.required<BlackjackTableView>();
  readonly names = input<SeatNames>({});
  readonly mySeat = input.required<number>();

  private readonly rooms = inject(RoomConnectionService);
  protected readonly open = signal(false);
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
    void this.rooms.kick(seat).catch(() => {});
  }
}
