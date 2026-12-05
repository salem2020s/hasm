import { PREFERENCE_KEYS, usePreferenceStore } from "@hasm/ui";
import { useCallback, useEffect, useState } from "react";
import { effectivePins } from "./model";

/** The pinned command ids of this device/session (device-local preference `workspace.quickAccess`; no server key yet, see D-426). */
export function usePins(): { pins: string[]; save(ids: string[]): void; reset(): void } {
  const store = usePreferenceStore();
  const [raw, setRaw] = useState<unknown>(() => { try { return store?.get(PREFERENCE_KEYS.quickAccess); } catch { return undefined; } });
  useEffect(() => store?.subscribe?.(() => { try { setRaw(store.get(PREFERENCE_KEYS.quickAccess)); } catch { /* best effort */ } }), [store]);
  const save = useCallback((ids: string[]) => { try { store?.set(PREFERENCE_KEYS.quickAccess, { v: 1, ids }); } catch { /* best effort */ } setRaw({ v: 1, ids }); }, [store]);
  const reset = useCallback(() => { try { store?.remove(PREFERENCE_KEYS.quickAccess); } catch { /* best effort */ } setRaw(undefined); }, [store]);
  return { pins: effectivePins(raw), save, reset };
}
