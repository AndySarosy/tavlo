import { seatStorage } from './seat-storage';

describe('seatStorage', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    try { localStorage.clear(); } catch { /* ignore */ }
  });

  it('round-trips a token per room code, case-insensitively', () => {
    seatStorage.save('BCDF', 'tok-1');
    expect(seatStorage.load('bcdf')).toBe('tok-1');
    expect(seatStorage.load('ZZZZ')).toBeNull();
  });

  it('seatStorage.load returns null when localStorage throws', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => { throw new Error('blocked'); });
    expect(seatStorage.load('BCDF')).toBeNull();
  });

  it('save does not throw when localStorage throws', () => {
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => { throw new Error('quota'); });
    expect(() => seatStorage.save('BCDF', 'tok')).not.toThrow();
  });
});
