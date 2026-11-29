// Mirrors of src/Tavlo.Engine/Blackjack/BlackjackViews.cs (camelCase JSON).

export type BlackjackPhase = 'betting' | 'playerTurns' | 'dealerTurn' | 'settled';

export interface HandPublic {
  cards: string[];
  total: number;
  bet: number;
  done: boolean;
}

export interface SeatPublic {
  seat: number;
  stack: number;
  hands: HandPublic[];
  sittingOut: boolean;
  /** This round's opening bet; 0 before betting. */
  bet: number;
}

export interface BlackjackTableView {
  phase: BlackjackPhase;
  /** "??" is the dealer's face-down hole card. */
  dealerCards: string[];
  dealerTotal: number | null;
  seats: SeatPublic[];
  currentSeat: number | null;
  /** Net chip change per seat number, only once the round has settled. */
  lastResults: Record<number, number> | null;
  currentHandIndex: number;
  minBet: number;
}

export interface BlackjackSeatView {
  table: BlackjackTableView;
  seat: number;
  /** Intent type names: "placeBet", "hit", "stand", "double", "split". */
  legalActions: string[];
}

export type SeatNames = Record<number, string>;

/** "+15", "−10" (true minus sign), "0". */
export function signedChips(n: number): string {
  if (n > 0) return `+${n.toLocaleString('en-US')}`;
  if (n < 0) return `−${Math.abs(n).toLocaleString('en-US')}`;
  return '0';
}
