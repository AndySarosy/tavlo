import { ScreenEnv, enterFullscreen, fullscreenMode, isFullscreen } from './fullscreen';

const IPHONE = 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 Version/18.0 Mobile/15E148 Safari/604.1';
const ANDROID = 'Mozilla/5.0 (Linux; Android 15; Pixel 9) AppleWebKit/537.36 Chrome/131.0 Mobile Safari/537.36';

function env(overrides: { ua?: string; enabled?: boolean; webkitOnly?: boolean; standalone?: boolean; displayMode?: string } = {}): ScreenEnv {
  const request = vi.fn().mockResolvedValue(undefined);
  const root: Record<string, unknown> = overrides.webkitOnly ? { webkitRequestFullscreen: request } : { requestFullscreen: request };
  return {
    doc: {
      documentElement: root,
      ...(overrides.webkitOnly ? { webkitFullscreenEnabled: overrides.enabled ?? false } : { fullscreenEnabled: overrides.enabled ?? false }),
      fullscreenElement: null,
    },
    nav: { userAgent: overrides.ua ?? ANDROID, maxTouchPoints: 5, platform: 'Linux', standalone: overrides.standalone },
    matchMedia: (q: string) => ({ matches: q === `(display-mode: ${overrides.displayMode})` }),
  } as unknown as ScreenEnv;
}

describe('fullscreenMode', () => {
  it('offers the button where the browser supports full screen', () => {
    expect(fullscreenMode(env({ enabled: true }))).toBe('button');
  });

  it('accepts the webkit-prefixed flag', () => {
    expect(fullscreenMode(env({ enabled: true, webkitOnly: true }))).toBe('button');
  });

  it('offers the Add to Home Screen hint on an iPhone, which has no full screen for pages', () => {
    expect(fullscreenMode(env({ ua: IPHONE, enabled: false }))).toBe('ios-hint');
  });

  it('offers nothing once opened from the home screen', () => {
    expect(fullscreenMode(env({ ua: IPHONE, standalone: true }))).toBe('none');
    expect(fullscreenMode(env({ enabled: true, displayMode: 'fullscreen' }))).toBe('none');
    expect(fullscreenMode(env({ enabled: true, displayMode: 'standalone' }))).toBe('none');
  });

  it('offers nothing on other browsers without support', () => {
    expect(fullscreenMode(env({ enabled: false }))).toBe('none');
  });
});

describe('enterFullscreen', () => {
  it('asks the page root to go full screen', async () => {
    const e = env({ enabled: true });
    await enterFullscreen(e.doc);
    expect((e.doc.documentElement as unknown as { requestFullscreen: () => void }).requestFullscreen).toHaveBeenCalled();
  });

  it('falls back to the webkit-prefixed call', async () => {
    const e = env({ enabled: true, webkitOnly: true });
    await enterFullscreen(e.doc);
    expect((e.doc.documentElement as unknown as { webkitRequestFullscreen: () => void }).webkitRequestFullscreen).toHaveBeenCalled();
  });

  it('swallows a refusal', async () => {
    const e = env({ enabled: true });
    (e.doc.documentElement as unknown as { requestFullscreen: ReturnType<typeof vi.fn> }).requestFullscreen.mockRejectedValue(new Error('denied'));
    await expect(enterFullscreen(e.doc)).resolves.toBeUndefined();
  });
});

describe('isFullscreen', () => {
  it('reads either the standard or the webkit element', () => {
    expect(isFullscreen({ fullscreenElement: null } as unknown as ScreenEnv['doc'])).toBe(false);
    expect(isFullscreen({ fullscreenElement: {} } as unknown as ScreenEnv['doc'])).toBe(true);
    expect(isFullscreen({ webkitFullscreenElement: {} } as unknown as ScreenEnv['doc'])).toBe(true);
  });
});
