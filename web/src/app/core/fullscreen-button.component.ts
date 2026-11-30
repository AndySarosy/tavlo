import { Component, DestroyRef, booleanAttribute, inject, input, signal } from '@angular/core';
import { SCREEN_ENV, enterFullscreen, fullscreenMode, isFullscreen } from './fullscreen';

/**
 * Hides the browser's address bar where possible. By default: a small fixed corner button where full
 * screen works. With `hint`: instead, a one-line "Add to Home Screen" tip, shown only on an iPhone.
 */
@Component({
  selector: 'app-fullscreen',
  template: `
    @if (!hint() && mode === 'button' && !active()) {
      <button type="button" class="fs" (click)="enter()" aria-label="Full screen" title="Full screen">⛶</button>
    } @else if (mode === 'ios-hint' && hint()) {
      <p class="muted tip">Tip: tap Share, then <strong>Add to Home Screen</strong>, to play full screen.</p>
    }
  `,
  styles: `
    :host { display: contents; }
    .fs {
      position: fixed; top: 8px; right: 8px; z-index: 5;
      min-height: 36px; width: 36px; margin: 0; padding: 0;
      font-size: 1.1rem; line-height: 1; border-radius: 8px;
      border-color: rgb(244 241 232 / 40%); background: rgb(0 0 0 / 25%);
    }
    .tip { font-size: 0.9rem; }
  `,
})
export class FullscreenButtonComponent {
  /** Render the iPhone "Add to Home Screen" tip instead of the corner button. */
  readonly hint = input(false, { transform: booleanAttribute });

  private readonly env = inject(SCREEN_ENV);
  protected readonly mode = fullscreenMode(this.env);
  protected readonly active = signal(isFullscreen(this.env.doc));

  constructor() {
    const sync = () => this.active.set(isFullscreen(this.env.doc));
    const events = ['fullscreenchange', 'webkitfullscreenchange'];
    events.forEach(e => this.env.doc.addEventListener(e, sync));
    inject(DestroyRef).onDestroy(() => events.forEach(e => this.env.doc.removeEventListener(e, sync)));
  }

  protected enter(): void {
    void enterFullscreen(this.env.doc);
  }
}
