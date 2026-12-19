/**
 * Reconnect detector (Phase 4.7 S4). Pure TypeScript: the platform supplies an `OnlineSource` (browser events, Tauri plugin, test fake) and
 * timers; nothing here touches `window`, `navigator` or the network by itself. It fires a listener ONLY on an offline to online transition
 * (debounced, optionally confirmed by a probe because `navigator.onLine` is optimistic) and never while stopped.
 */

export interface TimerPort {
  setTimeout(fn: () => void, ms: number): unknown;
  clearTimeout(handle: unknown): void;
}
/** Resolved at call time, so fake timers installed after import are honoured. */
export const defaultTimers: TimerPort = {
  setTimeout: (fn, ms) => globalThis.setTimeout(fn, ms),
  clearTimeout: (h) => globalThis.clearTimeout(h as ReturnType<typeof globalThis.setTimeout>),
};

export interface OnlineSource {
  isOnline(): boolean;
  /** Returns the unsubscribe function. */
  subscribe(listener: (online: boolean) => void): () => void;
}

/** Adapter over `window`-like targets (`online` / `offline` events). The caller passes the target and the state getter; no global is read here. */
export function eventTargetOnlineSource(target: { addEventListener(type: string, l: () => void): void; removeEventListener(type: string, l: () => void): void }, isOnline: () => boolean): OnlineSource {
  return {
    isOnline,
    subscribe(listener) {
      const on = () => listener(true);
      const off = () => listener(false);
      target.addEventListener("online", on);
      target.addEventListener("offline", off);
      return () => {
        target.removeEventListener("online", on);
        target.removeEventListener("offline", off);
      };
    },
  };
}

export interface ReconnectOptions {
  readonly source: OnlineSource;
  readonly timers?: TimerPort;
  /** Wait after an online event before confirming (flapping links). Default 1000 ms. */
  readonly debounceMs?: number;
  /** Optional reachability check of the real backend (for example a cheap authenticated GET). A rejection counts as unreachable. */
  readonly probe?: () => Promise<boolean>;
  /** Pause before asking the probe again while the source says online but the probe says unreachable. Default 5000 ms. */
  readonly probeRetryMs?: number;
}

export interface ReconnectDetector {
  start(): void;
  stop(): void;
  /** Listener for confirmed reconnects. Returns unsubscribe. A throwing listener never affects the others. */
  subscribe(listener: () => void): () => void;
}

export function createReconnectDetector(opts: ReconnectOptions): ReconnectDetector {
  const timers = opts.timers ?? defaultTimers;
  const debounceMs = opts.debounceMs ?? 1000;
  const retryMs = opts.probeRetryMs ?? 5000;
  const listeners = new Set<() => void>();
  let unsubscribe: (() => void) | null = null;
  let handle: unknown = null;
  let generation = 0; // invalidates timers and probes of an earlier state
  let connected = false; // last CONFIRMED state

  const clear = () => {
    if (handle !== null) timers.clearTimeout(handle);
    handle = null;
  };
  const fire = () => {
    for (const l of [...listeners]) {
      try { l(); } catch { /* isolated */ }
    }
  };
  const schedule = (ms: number, gen: number) => {
    clear();
    handle = timers.setTimeout(() => {
      handle = null;
      void confirm(gen);
    }, ms);
  };
  async function confirm(gen: number): Promise<void> {
    if (gen !== generation || !opts.source.isOnline()) return;
    let reachable = true;
    if (opts.probe) {
      try { reachable = await opts.probe(); } catch { reachable = false; }
    }
    if (gen !== generation) return; // stopped or went offline while probing
    if (!opts.source.isOnline()) return;
    if (!reachable) { schedule(retryMs, gen); return; }
    connected = true;
    fire();
  }
  const onChange = (online: boolean) => {
    generation++;
    clear();
    if (!online) { connected = false; return; }
    if (!connected) schedule(debounceMs, generation);
  };

  return {
    start() {
      if (unsubscribe) return;
      connected = opts.source.isOnline(); // the initial state is not a reconnect
      unsubscribe = opts.source.subscribe(onChange);
    },
    stop() {
      generation++;
      clear();
      unsubscribe?.();
      unsubscribe = null;
    },
    subscribe(listener) {
      listeners.add(listener);
      return () => { listeners.delete(listener); };
    },
  };
}
