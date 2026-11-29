type WakeLockNavigator = Navigator & { wakeLock?: { request(type: 'screen'): Promise<WakeLockSentinel> } };

/**
 * Keeps the screen awake while a table is showing. Browsers drop the lock when the page is hidden,
 * so it is re-acquired on `visibilitychange`. Returns a release function; a no-op where unsupported.
 */
export async function requestWakeLock(): Promise<() => void> {
  const nav = (typeof navigator === 'undefined' ? undefined : navigator) as WakeLockNavigator | undefined;
  if (!nav?.wakeLock) return () => {};

  let sentinel: WakeLockSentinel | undefined;
  let released = false;
  const acquire = async () => {
    try { sentinel = await nav.wakeLock!.request('screen'); } catch { /* denied or not visible */ }
  };
  const onVisibility = () => {
    if (!released && document.visibilityState === 'visible') void acquire();
  };

  await acquire();
  document.addEventListener('visibilitychange', onVisibility);
  return () => {
    released = true;
    document.removeEventListener('visibilitychange', onVisibility);
    sentinel?.release().catch(() => {});
  };
}
