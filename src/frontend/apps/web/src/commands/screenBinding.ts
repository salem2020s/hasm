/**
 * Screen bindings (Revision 5 slice R5-3b, D-432): a mounted list screen registers its OWN existing reload as the `refresh` action, so a command can run it without owning any screen logic.
 * Module-level and in memory only (no storage, no network): the capability `view.refresh` exists exactly while a screen is mounted and registered it, which is what makes the command available.
 * The handler is the screen's own loader (the same function its Retry button runs): it re-reads through the same authorized API calls, so authorization stays on the server and in the screen.
 */
export type ScreenAction = "refresh" | "create";
const handlers = new Map<ScreenAction, () => void>();
const listeners = new Set<() => void>();

/** Registers the handler of one action; the returned function removes it only if it is still the registered one (a newer screen's handler is never removed by an older one's cleanup). */
export function registerScreenAction(action: ScreenAction, run: () => void): () => void {
  handlers.set(action, run);
  listeners.forEach((l) => l());
  return () => { if (handlers.get(action) === run) { handlers.delete(action); listeners.forEach((l) => l()); } };
}
/** Capabilities the active screen currently advertises (`view.<action>`), for the command context. */
export function screenCapabilities(): string[] { return [...handlers.keys()].map((a) => `view.${a}`); }
/** The handlers as `CommandPorts.view` entries, read at the moment of choosing. */
export function screenViewPorts(): Partial<Record<ScreenAction, () => void>> {
  const out: Partial<Record<ScreenAction, () => void>> = {};
  for (const action of handlers.keys()) out[action] = () => handlers.get(action)?.();
  return out;
}
export function subscribeScreenActions(l: () => void): () => void { listeners.add(l); return () => { listeners.delete(l); }; }
