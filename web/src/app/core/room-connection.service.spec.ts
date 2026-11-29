import { TestBed } from '@angular/core/testing';
import { FakeHub } from './fake-hub';
import { HUB_CONNECTION_FACTORY, RoomConnectionService } from './room-connection.service';
import { seatStorage } from './seat-storage';
import { JoinResult } from './contracts';

describe('RoomConnectionService', () => {
  let hub: FakeHub;
  let service: RoomConnectionService;
  const joined: JoinResult = { roomCode: 'BCDF', seat: 2, displayName: 'Sam', seatToken: 'tok-2', isHost: false };

  beforeEach(() => {
    localStorage.clear();
    hub = new FakeHub();
    TestBed.configureTestingModule({
      providers: [{ provide: HUB_CONNECTION_FACTORY, useValue: () => hub.asConnection() }],
    });
    service = TestBed.inject(RoomConnectionService);
  });

  it('lastRejection updates on "rejected" event', () => {
    hub.emit('rejected', 'Not your turn');
    expect(service.lastRejection()).toBe('Not your turn');
  });

  it('lobby, view and tableView signals follow server events', () => {
    hub.emit('lobby', { roomCode: 'BCDF', seats: [], gameStarted: false, gameType: null });
    hub.emit('view', { seat: 1 });
    hub.emit('tableView', { phase: 'betting' });
    expect(service.lobby()?.roomCode).toBe('BCDF');
    expect(service.view()).toEqual({ seat: 1 });
    expect(service.tableView()).toEqual({ phase: 'betting' });
  });

  it('joinRoom uppercases the code, stores the seat token and sets joined', async () => {
    hub.results['JoinRoom'] = joined;
    await service.joinRoom('bcdf', 'Sam');
    expect(hub.invoked.at(-1)).toEqual({ method: 'JoinRoom', args: ['BCDF', 'Sam'] });
    expect(seatStorage.load('BCDF')).toBe('tok-2');
    expect(service.joined()).toEqual(joined);
    expect(service.status()).toBe('connected');
  });

  it('rejoin uses the stored token for the code', async () => {
    seatStorage.save('BCDF', 'tok-2');
    hub.results['Rejoin'] = joined;
    const result = await service.rejoin('bcdf');
    expect(hub.invoked.at(-1)).toEqual({ method: 'Rejoin', args: ['BCDF', 'tok-2'] });
    expect(result).toEqual(joined);
  });

  it('rejoin without a stored token does nothing and returns null', async () => {
    expect(await service.rejoin('BCDF')).toBeNull();
    expect(hub.invoked).toEqual([]);
  });

  it('rejoin is attempted again after an automatic reconnect', async () => {
    hub.results['JoinRoom'] = joined;
    hub.results['Rejoin'] = joined;
    await service.joinRoom('BCDF', 'Sam');
    hub.reconnecting?.();
    expect(service.status()).toBe('reconnecting');
    hub.reconnected?.('new-id');
    await vi.waitFor(() => expect(hub.invoked.at(-1)).toEqual({ method: 'Rejoin', args: ['BCDF', 'tok-2'] }));
    expect(service.status()).toBe('connected');
  });

  it('a failed rejoin forgets the stale token', async () => {
    seatStorage.save('BCDF', 'old');
    hub.errors['Rejoin'] = new Error('An unexpected error occurred invoking Rejoin on the server. HubException: Seat not found');
    await expect(service.rejoin('BCDF')).rejects.toThrow('Seat not found');
    expect(seatStorage.load('BCDF')).toBeNull();
  });

  it('sendIntent clears the previous rejection and invokes SendIntent', async () => {
    hub.results['JoinRoom'] = joined;
    await service.joinRoom('BCDF', 'Sam');
    hub.emit('rejected', 'Not your turn');
    await service.sendIntent({ type: 'hit' });
    expect(service.lastRejection()).toBeNull();
    expect(hub.invoked.at(-1)).toEqual({ method: 'SendIntent', args: [{ type: 'hit' }] });
  });

  it('echoes the latest view version on intents so the server can refuse a repeat', async () => {
    hub.results['JoinRoom'] = joined;
    await service.joinRoom('BCDF', 'Sam');
    hub.emit('view', { seat: 2 }, 7);
    await service.sendIntent({ type: 'hit' });
    expect(hub.invoked.at(-1)).toEqual({ method: 'SendIntent', args: [{ type: 'hit', expectedVersion: 7 }] });
  });

  it('keeps the seat token when the rejoin fails only because the network is down', async () => {
    seatStorage.save('BCDF', 'tok-2');
    hub.start = async () => { throw new Error('Failed to complete negotiation with the server'); };
    await expect(service.rejoin('BCDF')).rejects.toThrow();
    expect(seatStorage.load('BCDF')).toBe('tok-2');
  });

  it('after the connection closes, the next action reconnects and rejoins first', async () => {
    hub.results['JoinRoom'] = joined;
    hub.results['Rejoin'] = joined;
    await service.joinRoom('BCDF', 'Sam');
    hub.state = 'Disconnected' as never;
    hub.closed?.();
    expect(service.status()).toBe('disconnected');

    await service.sendIntent({ type: 'stand' });
    expect(hub.invoked.slice(-2).map(i => i.method)).toEqual(['Rejoin', 'SendIntent']);
    expect(service.status()).toBe('connected');
  });

  it('reconnects and rejoins when the page becomes visible after the connection closed', async () => {
    hub.results['JoinRoom'] = joined;
    hub.results['Rejoin'] = joined;
    await service.joinRoom('BCDF', 'Sam');
    hub.state = 'Disconnected' as never;
    hub.closed?.();

    document.dispatchEvent(new Event('visibilitychange'));
    await vi.waitFor(() => expect(hub.invoked.at(-1)?.method).toBe('Rejoin'));
    expect(service.status()).toBe('connected');
  });

  it('a failed sendIntent shows its error as a rejection', async () => {
    hub.results['JoinRoom'] = joined;
    await service.joinRoom('BCDF', 'Sam');
    hub.errors['SendIntent'] = new Error('An unexpected error occurred invoking SendIntent on the server. HubException: Join a room first');
    await service.sendIntent({ type: 'hit' }).catch(() => {});
    expect(service.lastRejection()).toBe('Join a room first');
  });

  it('counts rejection events separately from the visible message', async () => {
    hub.results['JoinRoom'] = joined;
    await service.joinRoom('BCDF', 'Sam');
    hub.emit('rejected', 'Not your turn');
    const count = service.rejections();
    await service.sendIntent({ type: 'hit' });
    expect(service.rejections()).toBe(count);
    hub.emit('rejected', 'Not your turn');
    expect(service.rejections()).toBe(count + 1);
  });

  it('kicked event clears the seat and the stored token', async () => {
    hub.results['JoinRoom'] = joined;
    await service.joinRoom('BCDF', 'Sam');
    hub.emit('kicked', 'You were removed from the room');
    expect(service.kicked()).toBe('You were removed from the room');
    expect(service.joined()).toBeNull();
    expect(seatStorage.load('BCDF')).toBeNull();
  });
});
