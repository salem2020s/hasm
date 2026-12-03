import { LEARNING_PREFERENCES, PREFERENCE_KEYS, isPreferenceSync, usePreferenceStore, usePreferenceVersion, type LearningSettingName, type PreferenceStore } from "@hasm/ui";
import { assistantBus } from "./assistant/events";
import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from "react";

/**
 * The four independent per-user learning choices (UI slice 6a, D-368): Contextual Learning Mode, Interactive guided assistance, Field-level help and First-visit walkthrough suggestions.
 * Each is its own boolean in the preference store (server registry keys `learningMode`, `learningGuided`, `learningFieldHelp`, `learningFirstVisit`); ALL default to OFF (absent = never chosen = OFF);
 * changing one never changes another; only a literal `true` counts (a store is untrusted input). Presentation consent only: nothing here is read by any save, validation, permission or accounting
 * path, and nothing about progress or usage is stored. The provider holds ONLY these booleans and the dialog flag, so a change re-renders its consumers, never the active document.
 */
export type LearningSettings = Readonly<Record<LearningSettingName, boolean>>;
export const LEARNING_OFF: LearningSettings = { mode: false, guided: false, fieldHelp: false, firstVisit: false };

function read(store: PreferenceStore | undefined): LearningSettings {
  const out: Record<LearningSettingName, boolean> = { ...LEARNING_OFF };
  for (const [name, key] of LEARNING_PREFERENCES) { try { out[name] = store?.get(key) === true; } catch { out[name] = false; } }
  return out;
}

/**
 * One-time migration of the interim state (O-1, D-368). A user with NO stored `learning.mode` who had explicitly opted into the Learning panel (`workspace.panels.learning === true`, an explicit choice made before
 * these settings existed) gets Learning Mode ON (a real, explicit, server-saved choice) and nothing else is ever written: the other three choices stay at their absent default OFF. Every other user gets no row at all.
 * The device-local marker `learning.migrated` records that the panel flag was considered, so a panel the user opens LATER is never read as an opt-in; the marker and the panel flag are wiped together at sign-out.
 * Idempotent: a stored choice (true or false) is never overwritten. With a server-backed store it runs only after a successful load (never over a row it has not read).
 */
export function migrateLearningSettings(store: PreferenceStore | undefined): boolean {
  if (!store) return false;
  try {
    if (isPreferenceSync(store) && store.status !== "synced") return false;
    if (store.get(PREFERENCE_KEYS.learningMigrated) === true) return false;
    store.set(PREFERENCE_KEYS.learningMigrated, true);
    if (store.get(PREFERENCE_KEYS.learningMode) !== undefined) return false;
    const panels = store.get(PREFERENCE_KEYS.workspacePanels);
    const optedIn = !!panels && typeof panels === "object" && (panels as { learning?: unknown }).learning === true;
    if (!optedIn) return false;
    store.set(PREFERENCE_KEYS.learningMode, true);
    return true;
  } catch { return false; }
}

interface Api {
  settings: LearningSettings;
  set(name: LearningSettingName, value: boolean): void;
  preferencesOpen: boolean;
  openPreferences(): void;
  closePreferences(): void;
}
const NONE: Api = { settings: LEARNING_OFF, set: () => undefined, preferencesOpen: false, openPreferences: () => undefined, closePreferences: () => undefined };
const Ctx = createContext<Api>(NONE);
/** Without a provider (an isolated component) every choice is off. */
export const useLearningSettings = (): Api => useContext(Ctx);

export function LearningSettingsProvider({ children }: { children: ReactNode }) {
  const store = usePreferenceStore();
  const version = usePreferenceVersion();
  const [settings, setSettings] = useState<LearningSettings>(() => { migrateLearningSettings(store); return read(store); });
  const [preferencesOpen, setOpen] = useState(false);
  // A load that ends after the shell was shown (slow server) may change no cached value, so the store never notifies: until the migration has run, look again until the store reports "synced" (a bounded wait, then the next app start).
  useEffect(() => {
    if (!store || !isPreferenceSync(store) || store.get(PREFERENCE_KEYS.learningMigrated) === true) return;
    let tries = 0;
    const id = setInterval(() => {
      tries++;
      if (store.status === "synced") { clearInterval(id); migrateLearningSettings(store); setSettings(read(store)); }
      else if (store.status === "local" || tries > 120) clearInterval(id);
    }, 500);
    return () => clearInterval(id);
  }, [store]);
  // The store reported values from outside (the server answer after sign-in, another user's cache wiped): read again. A slow load that ended after the shell was shown also migrates here.
  useEffect(() => { if (version > 0) { migrateLearningSettings(store); setSettings(read(store)); } }, [version, store]);
  const set = useCallback((name: LearningSettingName, value: boolean) => {
    const entry = LEARNING_PREFERENCES.find((e) => e[0] === name);
    if (!entry) return;
    try { store?.set(entry[1], value); } catch { /* best effort: the choice still applies in this session */ }
    if (name === "guided" && !value) assistantBus.clear();   // switching Interactive guided assistance off ends every guided procedure, paused ones too
    setSettings((cur) => (cur[name] === value ? cur : { ...cur, [name]: value }));   // exactly this one choice changes
  }, [store]);
  // Switching guided assistance off in ANY way (the user, or a preference sync from the server) ends every guided procedure, paused ones too.
  const wasGuided = useRef(settings.guided);
  useEffect(() => { if (wasGuided.current && !settings.guided) assistantBus.clear(); wasGuided.current = settings.guided; }, [settings.guided]);
  // The provider lives as long as the shell: sign-out and a company switch replace the shell, and every guided procedure of the old session ends with it.
  useEffect(() => () => { assistantBus.clear(); }, []);
  const openPreferences = useCallback(() => setOpen(true), []);
  const closePreferences = useCallback(() => setOpen(false), []);
  const value = useMemo<Api>(() => ({ settings, set, preferencesOpen, openPreferences, closePreferences }), [settings, set, preferencesOpen, openPreferences, closePreferences]);
  return <Ctx.Provider value={value}>{children}</Ctx.Provider>;
}
