import { useCallback, useEffect, useLayoutEffect, useState } from "react";
import { PREFERENCE_KEYS, type PreferenceStore } from "./PreferenceStore";
import { usePreferenceStore, usePreferenceVersion } from "./ViewPreferences";

/**
 * Display preferences (Workspace plan W1-S5, D-309): the user's text size and density. ONE implementation for Web and Tauri. Presentation only: the choice sets two
 * attributes on the root element, and `tokens.css` re-defines individual token steps under them (never a global zoom or `transform: scale`). The default
 * (compact, default size) is the unchanged UI-1 scale. Stored through the PreferenceStore as the device-local cache key `workspace.display` (no server registry key yet).
 */
export const TEXT_SIZES = ["default", "large", "xlarge"] as const;
export const DENSITIES = ["compact", "comfortable"] as const;
export type TextSize = (typeof TEXT_SIZES)[number];
export type Density = (typeof DENSITIES)[number];
export interface DisplayChoice { textSize: TextSize; density: Density }
export const DEFAULT_DISPLAY: DisplayChoice = { textSize: "default", density: "compact" };

/** Validates untrusted stored data field by field; anything unknown falls back to the default. */
export function readDisplay(raw: unknown): DisplayChoice {
  const o = raw && typeof raw === "object" && !Array.isArray(raw) ? (raw as Record<string, unknown>) : {};
  return {
    textSize: (TEXT_SIZES as readonly unknown[]).includes(o.textSize) ? (o.textSize as TextSize) : DEFAULT_DISPLAY.textSize,
    density: (DENSITIES as readonly unknown[]).includes(o.density) ? (o.density as Density) : DEFAULT_DISPLAY.density,
  };
}

function load(store: PreferenceStore | undefined): DisplayChoice { try { return readDisplay(store?.get(PREFERENCE_KEYS.workspaceDisplay)); } catch { return DEFAULT_DISPLAY; } }

/** Puts the choice on the root element; the defaults remove the attributes so the unchanged tokens apply. */
export function applyDisplay(c: DisplayChoice, root: HTMLElement | null = typeof document !== "undefined" ? document.documentElement : null): void {
  if (!root) return;
  if (c.textSize === "default") root.removeAttribute("data-text-size"); else root.setAttribute("data-text-size", c.textSize);
  if (c.density === "compact") root.removeAttribute("data-density"); else root.setAttribute("data-density", c.density);
}

export interface DisplayControls {
  choice: DisplayChoice;
  setTextSize(v: TextSize): void;
  setDensity(v: Density): void;
  reset(): void;
}

/**
 * Reads, applies and persists the choice. Mount it only while a user is signed in: unmounting (sign-out) removes the attributes, and a different user's cache
 * is wiped by the store (`workspace.display` is a workspace key), which notifies this hook to read again.
 */
export function useDisplayPreferences(): DisplayControls {
  const store = usePreferenceStore();
  const version = usePreferenceVersion();
  const [choice, setChoice] = useState<DisplayChoice>(() => load(store));
  useEffect(() => { if (version > 0) setChoice(load(store)); }, [version, store]);
  useLayoutEffect(() => { applyDisplay(choice); }, [choice]);
  useLayoutEffect(() => () => applyDisplay(DEFAULT_DISPLAY), []);
  const persist = useCallback((next: DisplayChoice) => {
    setChoice(next);
    try {
      if (next.textSize === DEFAULT_DISPLAY.textSize && next.density === DEFAULT_DISPLAY.density) store?.remove(PREFERENCE_KEYS.workspaceDisplay);
      else store?.set(PREFERENCE_KEYS.workspaceDisplay, next);
    } catch { /* best effort */ }
  }, [store]);
  return {
    choice,
    setTextSize: (v) => persist({ ...choice, textSize: v }),
    setDensity: (v) => persist({ ...choice, density: v }),
    reset: () => persist(DEFAULT_DISPLAY),
  };
}
