import { useEffect, useSyncExternalStore } from "react";

/**
 * Information Panel data channel (W2-S2). A screen PUBLISHES the values it already holds (loaded from the server by the screen itself, or typed on it);
 * the panel only DISPLAYS them. There is no new request here and no value is recomputed: a figure the screen did not publish is never shown.
 * One snapshot at a time (the screen currently mounted for the route); it is cleared when the publisher unmounts or publishes `null`.
 */
export interface InfoSnapshot { pageId: string; data: unknown }

let snapshot: InfoSnapshot | null = null;
const listeners = new Set<() => void>();
const emit = () => listeners.forEach((l) => l());

export function publishInfo(pageId: string, data: unknown): void { if (data == null) { clearInfo(pageId); return; } snapshot = { pageId, data }; emit(); }
export function clearInfo(pageId: string): void { if (snapshot?.pageId === pageId) { snapshot = null; emit(); } }
export function useInfoSnapshot(): InfoSnapshot | null {
  return useSyncExternalStore((cb) => { listeners.add(cb); return () => { listeners.delete(cb); }; }, () => snapshot, () => null);
}

/** Called by a screen with memoized `data` (null = nothing selected). Clears itself on unmount so a stale value never outlives its screen. */
export function useInfoPublisher(pageId: string, data: unknown): void {
  useEffect(() => { publishInfo(pageId, data); }, [pageId, data]);
  useEffect(() => () => clearInfo(pageId), [pageId]);
}
