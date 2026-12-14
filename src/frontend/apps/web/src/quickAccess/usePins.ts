import { PREFERENCE_KEYS, usePreferenceStore } from "@hasm/ui";
import { useEffect, useState } from "react";
import { effectivePins, readPins } from "./model";

interface PinPreference {
  v: 1;
  ids?: string[];
  toolbarIds?: string[];
}

function readPreference(raw: unknown): PinPreference {
  const toolbar = typeof raw === "object" && raw !== null
    ? readPins({ v: (raw as PinPreference).v, ids: (raw as PinPreference).toolbarIds }) : null;
  return { v: 1, ids: readPins(raw) ?? undefined, toolbarIds: toolbar ?? undefined };
}

/** The palette and the toolbar have independent layouts in the same device-local preference. */
export function usePins() {
  const store = usePreferenceStore();
  const read = () => {
    try { return readPreference(store?.get(PREFERENCE_KEYS.quickAccess)); }
    catch { return readPreference(undefined); }
  };
  const [raw, setRaw] = useState(read);
  useEffect(() => store?.subscribe?.(() => setRaw(read())), [store]);
  const write = (value: PinPreference) => {
    try {
      if (value.ids === undefined && value.toolbarIds === undefined) store?.remove(PREFERENCE_KEYS.quickAccess);
      else store?.set(PREFERENCE_KEYS.quickAccess, value);
    } catch { /* best effort */ }
    setRaw(value);
  };
  return {
    pins: effectivePins(raw), toolbarIds: raw.toolbarIds ?? null,
    save: (ids: string[]) => write({ ...raw, ids }),
    reset: () => write({ ...raw, ids: undefined }),
    saveToolbar: (toolbarIds: string[]) => write({ ...raw, toolbarIds }),
    resetToolbar: () => write({ ...raw, toolbarIds: undefined }),
  };
}
