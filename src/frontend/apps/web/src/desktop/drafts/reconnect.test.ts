import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { createReconnectDetector, eventTargetOnlineSource, type OnlineSource } from "./reconnect";

function fakeSource(initial: boolean) {
  let online = initial;
  const listeners = new Set<(o: boolean) => void>();
  const source: OnlineSource = { isOnline: () => online, subscribe: (l) => { listeners.add(l); return () => { listeners.delete(l); }; } };
  return { source, set(o: boolean) { online = o; [...listeners].forEach((l) => l(o)); }, count: () => listeners.size };
}

beforeEach(() => vi.useFakeTimers());
afterEach(() => vi.useRealTimers());

describe("reconnect detector", () => {
  it("fires once after debounce on offline -> online and not for the initial state", async () => {
    const f = fakeSource(true);
    const d = createReconnectDetector({ source: f.source, debounceMs: 100 });
    const fired = vi.fn();
    d.subscribe(fired);
    d.start();
    await vi.advanceTimersByTimeAsync(1000);
    expect(fired).not.toHaveBeenCalled();
    f.set(false);
    f.set(true);
    await vi.advanceTimersByTimeAsync(99);
    expect(fired).not.toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(1);
    expect(fired).toHaveBeenCalledTimes(1);
    f.set(true); // repeated online event while connected: nothing
    await vi.advanceTimersByTimeAsync(1000);
    expect(fired).toHaveBeenCalledTimes(1);
  });
  it("flapping offline within the debounce cancels", async () => {
    const f = fakeSource(false);
    const d = createReconnectDetector({ source: f.source, debounceMs: 100 });
    const fired = vi.fn();
    d.subscribe(fired);
    d.start();
    f.set(true);
    await vi.advanceTimersByTimeAsync(50);
    f.set(false);
    await vi.advanceTimersByTimeAsync(500);
    expect(fired).not.toHaveBeenCalled();
  });
  it("the probe must confirm; unreachable retries with the retry pause; a rejection counts as unreachable", async () => {
    const f = fakeSource(false);
    const results: Array<boolean | Error> = [false, new Error("x"), true];
    const probe = vi.fn(async () => { const r = results.shift()!; if (r instanceof Error) throw r; return r; });
    const d = createReconnectDetector({ source: f.source, debounceMs: 10, probe, probeRetryMs: 100 });
    const fired = vi.fn();
    d.subscribe(fired);
    d.start();
    f.set(true);
    await vi.advanceTimersByTimeAsync(10);
    expect(probe).toHaveBeenCalledTimes(1);
    expect(fired).not.toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(100);
    expect(probe).toHaveBeenCalledTimes(2);
    await vi.advanceTimersByTimeAsync(100);
    expect(probe).toHaveBeenCalledTimes(3);
    expect(fired).toHaveBeenCalledTimes(1);
  });
  it("going offline while the probe is pending drops the result", async () => {
    const f = fakeSource(false);
    let resolve!: (v: boolean) => void;
    const probe = () => new Promise<boolean>((r) => { resolve = r; });
    const d = createReconnectDetector({ source: f.source, debounceMs: 10, probe });
    const fired = vi.fn();
    d.subscribe(fired);
    d.start();
    f.set(true);
    await vi.advanceTimersByTimeAsync(10);
    f.set(false);
    resolve(true);
    await vi.advanceTimersByTimeAsync(10);
    expect(fired).not.toHaveBeenCalled();
  });
  it("stop clears timers and unsubscribes; listener errors are isolated", async () => {
    const f = fakeSource(false);
    const d = createReconnectDetector({ source: f.source, debounceMs: 10 });
    const ok = vi.fn();
    d.subscribe(() => { throw new Error("boom"); });
    d.subscribe(ok);
    d.start();
    f.set(true);
    await vi.advanceTimersByTimeAsync(10);
    expect(ok).toHaveBeenCalledTimes(1);
    f.set(false);
    f.set(true);
    d.stop();
    expect(f.count()).toBe(0);
    expect(vi.getTimerCount()).toBe(0);
    await vi.advanceTimersByTimeAsync(1000);
    expect(ok).toHaveBeenCalledTimes(1);
  });
  it("eventTargetOnlineSource wires online/offline events", () => {
    const handlers = new Map<string, () => void>();
    const target = { addEventListener: (t: string, l: () => void) => { handlers.set(t, l); }, removeEventListener: (t: string) => { handlers.delete(t); } };
    const src = eventTargetOnlineSource(target, () => true);
    const seen: boolean[] = [];
    const un = src.subscribe((o) => seen.push(o));
    handlers.get("online")!();
    handlers.get("offline")!();
    expect(seen).toEqual([true, false]);
    un();
    expect(handlers.size).toBe(0);
  });
});
