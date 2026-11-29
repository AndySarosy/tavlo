import { TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { BlackjackPlayerComponent } from './blackjack-player.component';
import { CardComponent } from './card.component';
import { BlackjackTableComponent } from './blackjack-table.component';
import { BlackjackSeatView, BlackjackTableView } from './blackjack-contracts';
import { RoomConnectionService } from '../../core/room-connection.service';

function table(overrides: Partial<BlackjackTableView> = {}): BlackjackTableView {
  return {
    phase: 'playerTurns',
    dealerCards: ['7C', '??'],
    dealerTotal: null,
    seats: [
      { seat: 1, stack: 990, hands: [{ cards: ['9C', 'KD'], total: 19, bet: 10, done: false }], sittingOut: false, bet: 10 },
      { seat: 2, stack: 990, hands: [{ cards: ['9H', '8S'], total: 17, bet: 10, done: false }], sittingOut: false, bet: 10 },
    ],
    currentSeat: 1,
    lastResults: null,
    currentHandIndex: 0,
    minBet: 10,
    ...overrides,
  };
}

function seatView(legalActions: string[], t = table()): BlackjackSeatView {
  return { table: t, seat: 1, legalActions };
}

/** Behaves like RoomConnectionService: sendIntent clears the visible rejection at once. */
function mockService() {
  const lastRejection = signal<string | null>(null);
  const rejections = signal(0);
  return {
    sendIntent: vi.fn().mockImplementation(async () => { lastRejection.set(null); }),
    kick: vi.fn().mockResolvedValue(undefined),
    lastRejection,
    rejections,
    reject(message: string) { lastRejection.set(message); rejections.update(n => n + 1); },
    clearRejection: vi.fn(),
  };
}

async function setup(view: BlackjackSeatView) {
  const svc = mockService();
  await TestBed.configureTestingModule({
    imports: [BlackjackPlayerComponent],
    providers: [{ provide: RoomConnectionService, useValue: svc }],
  }).compileComponents();
  const fixture = TestBed.createComponent(BlackjackPlayerComponent);
  fixture.componentRef.setInput('view', view);
  fixture.componentRef.setInput('names', { 1: 'Andy', 2: 'Sam' });
  fixture.componentRef.setInput('isHost', false);
  await fixture.whenStable();
  const el = fixture.nativeElement as HTMLElement;
  const actionButtons = () => Array.from(el.querySelectorAll<HTMLButtonElement>('.actions button'));
  return { fixture, svc, el, actionButtons };
}

describe('BlackjackPlayerComponent', () => {
  it('renders only the buttons listed in legalActions', async () => {
    const { actionButtons } = await setup(seatView(['hit', 'stand']));
    expect(actionButtons().map(b => b.textContent?.trim())).toEqual(['Hit', 'Stand']);
  });

  it('renders no action buttons when it is not your turn', async () => {
    const { actionButtons, el } = await setup(seatView([]));
    expect(actionButtons()).toEqual([]);
    expect(el.textContent).toContain('Andy');
  });

  it('disables actions after a tap until the next view', async () => {
    const { fixture, svc, actionButtons } = await setup(seatView(['hit', 'stand', 'double']));
    actionButtons()[0].click();
    await fixture.whenStable();
    expect(svc.sendIntent).toHaveBeenCalledWith({ type: 'hit' });
    expect(actionButtons().every(b => b.disabled)).toBe(true);

    actionButtons()[1].click();                       // a double-tap sends nothing more
    expect(svc.sendIntent).toHaveBeenCalledTimes(1);

    fixture.componentRef.setInput('view', seatView(['hit', 'stand']));
    await fixture.whenStable();
    expect(actionButtons().every(b => !b.disabled)).toBe(true);
  });

  it('re-enables actions when the server rejects the tap', async () => {
    const { fixture, svc, actionButtons } = await setup(seatView(['hit', 'stand']));
    actionButtons()[0].click();
    await fixture.whenStable();
    svc.reject('Not your turn');
    await fixture.whenStable();
    expect(actionButtons().every(b => !b.disabled)).toBe(true);
    expect((fixture.nativeElement as HTMLElement).querySelector('.toast')?.textContent).toContain('Not your turn');
  });

  it('a tap while a rejection toast is showing still disables actions', async () => {
    const { fixture, svc, actionButtons } = await setup(seatView(['hit', 'stand']));
    svc.reject('Not your turn');
    await fixture.whenStable();
    actionButtons()[0].click();
    await fixture.whenStable();
    expect(actionButtons().every(b => b.disabled)).toBe(true);
    actionButtons()[0].click();
    expect(svc.sendIntent).toHaveBeenCalledTimes(1);
  });

  it('places a bet from a quick chip', async () => {
    const { fixture, svc, el } = await setup(seatView(['placeBet'], table({ phase: 'betting', dealerCards: [], currentSeat: null })));
    const chip = Array.from(el.querySelectorAll<HTMLButtonElement>('.chips button')).find(b => b.textContent?.trim() === '25')!;
    chip.click();
    await fixture.whenStable();
    (el.querySelector('.bet-form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    await fixture.whenStable();
    expect(svc.sendIntent).toHaveBeenCalledWith({ type: 'placeBet', amount: 25 });
  });

  it('shows round results as signed chip changes', async () => {
    const settled = table({ phase: 'settled', dealerCards: ['7C', '10D'], dealerTotal: 17, currentSeat: null, lastResults: { 1: 15, 2: -10 } });
    const { el } = await setup(seatView([], settled));
    expect(el.textContent).toContain('+15');
    expect(el.textContent).toContain('−10');
  });
});

describe('CardComponent', () => {
  it('shows "??" card back for hidden hole card', async () => {
    await TestBed.configureTestingModule({ imports: [CardComponent] }).compileComponents();
    const fixture = TestBed.createComponent(CardComponent);
    fixture.componentRef.setInput('card', '??');
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('.card.back')).not.toBeNull();
    expect(el.textContent).not.toContain('?');
  });

  it('shows rank and suit for a face-up card', async () => {
    await TestBed.configureTestingModule({ imports: [CardComponent] }).compileComponents();
    const fixture = TestBed.createComponent(CardComponent);
    fixture.componentRef.setInput('card', '10H');
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('10');
    expect(el.textContent).toContain('♥');
    expect(el.querySelector('.card.red')).not.toBeNull();
    expect(el.querySelector('.card')?.getAttribute('aria-label')).toBe('10 of hearts');
  });
});

describe('BlackjackTableComponent', () => {
  it('renders the dealer hole card as a card back', async () => {
    await TestBed.configureTestingModule({ imports: [BlackjackTableComponent] }).compileComponents();
    const fixture = TestBed.createComponent(BlackjackTableComponent);
    fixture.componentRef.setInput('view', table());
    fixture.componentRef.setInput('names', { 1: 'Andy', 2: 'Sam' });
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelectorAll('.dealer .card.back').length).toBe(1);
    expect(el.querySelector('.seat.current')?.textContent).toContain('Andy');
  });
});
