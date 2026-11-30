/** A tiny in-memory signal: `auth.handleError` raises it when a call failed without any answer (fetch TypeError), so the status bar can re-check readiness. No data travels with it. */
const listeners = new Set<() => void>();
export function notifyNetworkError(): void { for (const l of [...listeners]) { try { l(); } catch { /* a listener never breaks error handling */ } } }
export function onNetworkError(listener: () => void): () => void { listeners.add(listener); return () => { listeners.delete(listener); }; }
