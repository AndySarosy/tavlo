import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { signal } from '@angular/core';
import { JoinComponent } from './join.component';
import { RoomConnectionService } from '../../core/room-connection.service';
import { seatStorage } from '../../core/seat-storage';

const seated = { roomCode: 'BCDF', seat: 2, displayName: 'Sam', seatToken: 't', isHost: false };

function mockService() {
  return {
    joinRoom: vi.fn().mockResolvedValue(seated),
    rejoin: vi.fn().mockResolvedValue(seated),
    status: signal('disconnected'),
  };
}

async function setup(code = 'bcdf') {
  const svc = mockService();
  await TestBed.configureTestingModule({
    imports: [JoinComponent],
    providers: [provideRouter([]), { provide: RoomConnectionService, useValue: svc }],
  }).compileComponents();
  const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  const fixture = TestBed.createComponent(JoinComponent);
  fixture.componentRef.setInput('code', code);
  await fixture.whenStable();
  return { fixture, svc, navigate, el: fixture.nativeElement as HTMLElement };
}

async function submit(el: HTMLElement, fixture: { whenStable(): Promise<unknown> }, name: string) {
  const input = el.querySelector('input') as HTMLInputElement;
  input.value = name;
  input.dispatchEvent(new Event('input'));
  (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
  await fixture.whenStable();
}

describe('JoinComponent', () => {
  beforeEach(() => localStorage.clear());

  it('join form rejects empty and >20-char names', async () => {
    const { fixture, svc, el } = await setup();
    await submit(el, fixture, '   ');
    expect(el.textContent).toContain('Enter a name');
    await submit(el, fixture, 'A'.repeat(21));
    expect(el.textContent).toContain('20 characters or fewer');
    expect(svc.joinRoom).not.toHaveBeenCalled();
  });

  it('joins with a valid name and goes to the room', async () => {
    const { fixture, svc, el, navigate } = await setup();
    await submit(el, fixture, ' Sam ');
    expect(svc.joinRoom).toHaveBeenCalledWith('BCDF', 'Sam');
    expect(navigate).toHaveBeenCalledWith(['/room', 'BCDF']);
  });

  it('shows hub errors inline', async () => {
    const { fixture, svc, el } = await setup();
    svc.joinRoom.mockRejectedValue(new Error('An unexpected error occurred invoking JoinRoom on the server. HubException: This room is full.'));
    await submit(el, fixture, 'Sam');
    expect(el.textContent).toContain('This room is full.');
    expect(el.textContent).not.toContain('HubException');
  });

  it('rejoin is attempted on init when a token is stored for the route code', async () => {
    seatStorage.save('BCDF', 'stored');
    const { svc, navigate } = await setup('bcdf');
    expect(svc.rejoin).toHaveBeenCalledWith('BCDF');
    expect(navigate).toHaveBeenCalledWith(['/room', 'BCDF']);
  });

  it('does not try to rejoin without a stored token', async () => {
    const { svc } = await setup();
    expect(svc.rejoin).not.toHaveBeenCalled();
  });
});
