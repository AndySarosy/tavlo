import { TestBed } from '@angular/core/testing';
import { FullscreenButtonComponent } from './fullscreen-button.component';
import { SCREEN_ENV, ScreenEnv } from './fullscreen';

function fakeEnv(mode: 'button' | 'ios-hint'): ScreenEnv {
  const root = { requestFullscreen: vi.fn().mockResolvedValue(undefined) };
  return {
    doc: Object.assign(new EventTarget(), {
      documentElement: root,
      fullscreenEnabled: mode === 'button',
      fullscreenElement: null,
    }),
    nav: { userAgent: mode === 'ios-hint' ? 'iPhone' : 'Android', maxTouchPoints: 5, platform: 'x' },
    matchMedia: () => ({ matches: false }),
  } as unknown as ScreenEnv;
}

async function setup(mode: 'button' | 'ios-hint', hint: boolean) {
  const env = fakeEnv(mode);
  await TestBed.configureTestingModule({
    imports: [FullscreenButtonComponent],
    providers: [{ provide: SCREEN_ENV, useValue: env }],
  }).compileComponents();
  const fixture = TestBed.createComponent(FullscreenButtonComponent);
  fixture.componentRef.setInput('hint', hint);
  await fixture.whenStable();
  return { fixture, env, el: fixture.nativeElement as HTMLElement };
}

describe('FullscreenButtonComponent', () => {
  it('goes full screen when tapped, and hides itself while full screen', async () => {
    const { fixture, env, el } = await setup('button', false);
    el.querySelector('button')!.click();
    expect((env.doc.documentElement as unknown as { requestFullscreen: () => void }).requestFullscreen).toHaveBeenCalled();

    (env.doc as unknown as { fullscreenElement: unknown }).fullscreenElement = {};
    (env.doc as unknown as EventTarget).dispatchEvent(new Event('fullscreenchange'));
    await fixture.whenStable();
    expect(el.querySelector('button')).toBeNull();
  });

  it('shows the Add to Home Screen tip on an iPhone', async () => {
    const { el } = await setup('ios-hint', true);
    expect(el.querySelector('button')).toBeNull();
    expect(el.textContent).toContain('Add to Home Screen');
  });

  it('shows only the tip when asked for it, never a second button', async () => {
    const { el } = await setup('button', true);
    expect(el.querySelector('button')).toBeNull();
    expect(el.textContent?.trim()).toBe('');
  });

  it('leaves the tip out where it is not wanted', async () => {
    const { el } = await setup('ios-hint', false);
    expect(el.textContent?.trim()).toBe('');
  });
});
