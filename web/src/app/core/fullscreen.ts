import { InjectionToken } from '@angular/core';

/** The browser objects full-screen support reads, injectable so tests can fake them. */
export interface ScreenEnv {
  doc: Document;
  nav: Navigator;
  matchMedia: (query: string) => { matches: boolean };
}

export const SCREEN_ENV = new InjectionToken<ScreenEnv>('SCREEN_ENV', {
  providedIn: 'root',
  factory: () => ({ doc: document, nav: navigator, matchMedia: q => window.matchMedia(q) }),
});

/**
 * What to offer for hiding the browser's address bar:
 * - 'button': the Fullscreen API works here (Android, iPad, desktop); it needs a tap to start.
 * - 'ios-hint': an iPhone, where pages can't go full screen but "Add to Home Screen" opens Tavlo without browser bars.
 * - 'none': already opened from the home screen, or no way to do it.
 */
export type FullscreenMode = 'button' | 'ios-hint' | 'none';

export function fullscreenMode(env: ScreenEnv): FullscreenMode {
  if (isInstalled(env)) return 'none';
  const doc = env.doc as WebkitDocument;
  if (doc.fullscreenEnabled || doc.webkitFullscreenEnabled) return 'button';
  if (/iPhone|iPod/.test(env.nav.userAgent)) return 'ios-hint';
  return 'none';
}

export function isFullscreen(doc: Document): boolean {
  const d = doc as WebkitDocument;
  return !!(d.fullscreenElement ?? d.webkitFullscreenElement);
}

/** Puts the whole page in full screen. Must run inside a tap handler; a refusal is ignored. */
export async function enterFullscreen(doc: Document): Promise<void> {
  const root = doc.documentElement as WebkitElement;
  try {
    if (root.requestFullscreen) await root.requestFullscreen({ navigationUI: 'hide' });
    else await root.webkitRequestFullscreen?.();
  } catch {
    // The browser said no (no user gesture, or a policy); the button simply stays.
  }
}

function isInstalled(env: ScreenEnv): boolean {
  return (env.nav as { standalone?: boolean }).standalone === true
    || env.matchMedia('(display-mode: fullscreen)').matches
    || env.matchMedia('(display-mode: standalone)').matches;
}

type WebkitDocument = Document & { webkitFullscreenEnabled?: boolean; webkitFullscreenElement?: Element | null };
type WebkitElement = HTMLElement & { webkitRequestFullscreen?: () => Promise<void> | void };
