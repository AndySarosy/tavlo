import { TestBed } from '@angular/core/testing';
import { HostMenuComponent } from './host-menu.component';
import { BlackjackTableView } from './blackjack-contracts';
import { RoomConnectionService } from '../../core/room-connection.service';

function table(overrides: Partial<BlackjackTableView> = {}): BlackjackTableView {
  return {
    phase: 'settled',
    dealerCards: ['7C', 'KD'],
    dealerTotal: 17,
    seats: [
      { seat: 1, stack: 990, hands: [], sittingOut: false, bet: 10 },
      { seat: 2, stack: 990, hands: [], sittingOut: false, bet: 10 },
    ],
    currentSeat: null,
    lastResults: { 1: -10, 2: 10 },
    currentHandIndex: 0,
    minBet: 10,
    ...overrides,
  };
}

async function setup(view: BlackjackTableView) {
  const svc = {
    sendIntent: vi.fn().mockResolvedValue(undefined),
    kick: vi.fn().mockResolvedValue(undefined),
  };
  await TestBed.configureTestingModule({
    imports: [HostMenuComponent],
    providers: [{ provide: RoomConnectionService, useValue: svc }],
  }).compileComponents();
  const fixture = TestBed.createComponent(HostMenuComponent);
  fixture.componentRef.setInput('view', view);
  fixture.componentRef.setInput('names', { 1: 'Andy', 2: 'Sam' });
  fixture.componentRef.setInput('mySeat', 1);
  await fixture.whenStable();
  const el = fixture.nativeElement as HTMLElement;
  const button = (text: string) =>
    Array.from(el.querySelectorAll('button')).find(b => b.textContent?.trim().startsWith(text)) ?? null;
  return { fixture, svc, el, button };
}

describe('HostMenuComponent', () => {
  it('shows Next round straight away once the round has settled', async () => {
    const { fixture, svc, button } = await setup(table());
    button('Next round')!.click();
    await fixture.whenStable();
    expect(svc.sendIntent).toHaveBeenCalledWith({ type: 'nextRound' });
  });

  it('keeps the kick buttons hidden until "Remove a player" is tapped', async () => {
    const { fixture, button } = await setup(table());
    expect(button('Kick')).toBeNull();

    button('Remove a player')!.click();
    await fixture.whenStable();
    expect(button('Kick Sam')).not.toBeNull();
    expect(button('Kick Andy')).toBeNull();
  });

  it('shows nothing during play when there is nothing for the host to do but kick', async () => {
    const { button } = await setup(table({ phase: 'playerTurns', lastResults: null, currentSeat: 1 }));
    expect(button('Next round')).toBeNull();
    expect(button('Rebuy')).toBeNull();
    expect(button('Remove a player')).not.toBeNull();
  });
});
