import { Component, booleanAttribute, computed, input } from '@angular/core';

const SUITS: Record<string, { symbol: string; name: string; red: boolean }> = {
  C: { symbol: '♣', name: 'clubs', red: false },
  D: { symbol: '♦', name: 'diamonds', red: true },
  H: { symbol: '♥', name: 'hearts', red: true },
  S: { symbol: '♠', name: 'spades', red: false },
};
const RANK_NAMES: Record<string, string> = { J: 'Jack', Q: 'Queen', K: 'King', A: 'Ace' };

/** One playing card from notation like "10H" or "AS". "??" draws the card back. Original Tavlo face design. */
@Component({
  selector: 'app-card',
  template: `
    @if (face(); as f) {
      <span class="card" [class.red]="f.red" [class.small]="small()" [attr.aria-label]="f.label" role="img">
        <span class="corner">{{ f.rank }}<br />{{ f.symbol }}</span>
        <span class="pip">{{ f.symbol }}</span>
      </span>
    } @else {
      <span class="card back" [class.small]="small()" aria-label="face-down card" role="img"></span>
    }
  `,
  styles: `
    :host { display: inline-block; }
    .card {
      position: relative; display: inline-flex; align-items: center; justify-content: center;
      width: 64px; height: 90px; border-radius: 8px; background: var(--card); color: var(--card-black);
      box-shadow: 0 2px 6px rgb(0 0 0 / 35%); font-weight: 800; user-select: none;
    }
    .card.red { color: var(--card-red); }
    .corner { position: absolute; top: 4px; left: 6px; font-size: 0.95rem; line-height: 1; text-align: center; }
    .pip { font-size: 2.1rem; }
    .back {
      background: repeating-linear-gradient(45deg, #1e5c8a 0 6px, #2b74ab 6px 12px);
      border: 4px solid var(--card);
    }
    .small { width: 42px; height: 60px; border-radius: 6px; }
    .small .pip { font-size: 1.3rem; }
    .small .corner { font-size: 0.75rem; top: 3px; left: 4px; }
  `,
})
export class CardComponent {
  readonly card = input.required<string>();
  readonly small = input(false, { transform: booleanAttribute });

  protected readonly face = computed(() => {
    const c = this.card();
    const suit = SUITS[c.slice(-1)];
    if (c === '??' || !suit) return null;
    const rank = c.slice(0, -1);
    return { rank, symbol: suit.symbol, red: suit.red, label: `${RANK_NAMES[rank] ?? rank} of ${suit.name}` };
  });
}
