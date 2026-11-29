// Per-room seat tokens in localStorage. Every access is guarded: private browsing or blocked storage
// must never break joining — the guest just re-enters their name.

const key = (code: string) => `tavlo.seat.${code.trim().toUpperCase()}`;

export const seatStorage = {
  save(code: string, token: string): void {
    try { localStorage.setItem(key(code), token); } catch { /* storage unavailable */ }
  },
  load(code: string): string | null {
    try { return localStorage.getItem(key(code)); } catch { return null; }
  },
  clear(code: string): void {
    try { localStorage.removeItem(key(code)); } catch { /* storage unavailable */ }
  },
};
