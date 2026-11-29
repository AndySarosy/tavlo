/** Turns a SignalR invocation error into the player-facing message the hub sent. */
export function hubMessage(error: unknown): string {
  const message = error instanceof Error ? error.message : String(error ?? '');
  const marker = 'HubException: ';
  const at = message.indexOf(marker);
  if (at >= 0) return message.slice(at + marker.length).trim();
  return message || "Couldn't reach the game. Check your connection and try again.";
}
