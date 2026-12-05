import { ApiError, type ApiClient } from "@hasm/api-client";
import { PREFERENCE_KEYS, isPreferenceSync, useI18n, usePreferenceStore, type PreferenceTransport } from "@hasm/ui";
import { useEffect, useRef, useState } from "react";
import { useAuth } from "./auth";

/** The shared api client as the preference store's transport (Web: cookie + CSRF header, Desktop: bearer token; both through the one api client). 404 on a single read is "no row". */
export function preferenceTransport(api: ApiClient): PreferenceTransport {
  return {
    list: () => api.listPreferences(),
    get: async (key, screen) => {
      try { return await api.getPreference(key, screen); }
      catch (e) { if (e instanceof ApiError && e.status === 404) return null; throw e; }
    },
    put: (key, screen, value, revision) => api.putPreference(key, screen, value, revision),
    remove: (key, screen, revision) => api.deletePreference(key, screen, revision),
  };
}

const DEVICE_LOCALE_KEY = "hasm.locale";
/** Set at the first successful load on this device: the device key `hasm.locale` is imported as a user's preference at most ONCE per device (never a language the app itself applied, never for a second user). */
const LOCALE_IMPORT_MARKER = "hasm.locale.import.v1";
const importDone = (): boolean => { try { return localStorage.getItem(LOCALE_IMPORT_MARKER) !== null; } catch { return true; } };
const markImportDone = () => { try { localStorage.setItem(LOCALE_IMPORT_MARKER, "1"); } catch { /* none */ } };
/** The server preference `language` accepts "ar" and "en" only (server contract, unchanged). A device-only requested language such as "de" is never imported, saved or overwritten by this sync. */
const asLocale = (v: unknown): string | undefined => (v === "ar" || v === "en" ? v : undefined);
function deviceLocale(): string | undefined { try { return asLocale(localStorage.getItem(DEVICE_LOCALE_KEY)); } catch { return undefined; } }

/**
 * W1-S6: connects the signed-in user to the server-backed preference store and applies the language rules of plan 2.2a.
 * Renders nothing. Without a server-backed store (tests, a local-only store) it does nothing at all.
 *
 * Language precedence: the user's saved preference (server), then the company default language (existing company setting; only read with `company.settings.view`),
 * then the installer's initial default (the provider default). The device key `hasm.locale` is imported ONCE as the user's preference when the server has none
 * (and the key exists, i.e. the user ever chose a language on this device). Switching the language is immediate and local; it is saved in the background.
 */
let settleMs = 4000;
/** How long the signed-in shell waits for the preferences at most before it is shown anyway (tests shorten it). */
export const setPreferenceSettleTimeout = (ms: number) => { settleMs = ms; };

export function PreferenceSync({ onSettled }: { /** Called with the user id when the preference load and the language rules are done (also when they failed or timed out), and with null when nobody is signed in. */ onSettled?: (userId: string | null) => void } = {}) {
  const store = usePreferenceStore();
  const sync = isPreferenceSync(store) ? store : undefined;
  const auth = useAuth();
  const { requestedLocale: locale, setLocale } = useI18n();
  const [loadedFor, setLoadedFor] = useState<string | null>(null);
  const live = useRef({ locale, setLocale, api: auth.api, canSettings: auth.can("company.settings.view") });
  live.current = { locale, setLocale, api: auth.api, canSettings: auth.can("company.settings.view") };
  /** The language the server (or the rules) already stand for; a different current language is a user choice to save. */
  const known = useRef<string | undefined>(undefined);
  const userId = auth.phase === "ready" ? auth.user?.id ?? null : null;
  /** The language at the moment the load started: a different one when the load ends is the user's own switch while loading, which wins over the saved one. */
  const startLocale = useRef<string | undefined>(undefined);
  /** The language before any rule of a user was applied (the device/installer language): restored at sign-out. */
  const baseLocale = useRef<string | undefined>(undefined);
  const locked = auth.locked;
  const onSettledRef = useRef(onSettled);
  onSettledRef.current = onSettled;

  // Load after sign-in / company selection (again after a company change or an enrolment when the first attempt was refused or failed).
  useEffect(() => {
    if (!sync || !userId || locked) return;
    let cancelled = false;
    if (known.current === undefined) { startLocale.current ??= live.current.locale; baseLocale.current ??= startLocale.current; }
    void sync.attach(preferenceTransport(live.current.api), userId).then(async () => {
      if (cancelled || sync.status !== "synced") return;
      if (known.current === undefined) {
        const saved = asLocale(sync.get(PREFERENCE_KEYS.language));
        const first = !importDone();
        const importing = first && !saved && !!deviceLocale() && live.current.locale === startLocale.current;
        if (!importing) markImportDone();   // an import is marked only once the server ACKNOWLEDGED it (flush reports success); a failed, refused or locked import stays unmarked and is retried at the next load
        if (startLocale.current !== undefined && live.current.locale !== startLocale.current) known.current = startLocale.current;   // switched by the user while loading: that choice is saved below
        else if (saved) { known.current = saved; if (saved !== live.current.locale) live.current.setLocale(saved, { remember: false }); }
        else if (first && deviceLocale()) { known.current = deviceLocale(); sync.set(PREFERENCE_KEYS.language, known.current); void sync.flush(PREFERENCE_KEYS.language).then((ok) => { if (ok) markImportDone(); }); }   // one-time import of the device key (first load on this device only)
        else {
          known.current = live.current.locale;                                                                         // installer default stays unless the company states one
          if (live.current.canSettings && asLocale(live.current.locale)) {   // a device-requested language the server cannot hold (de) is the user's own choice: the company default does not replace it
            const before = live.current.locale;
            try {
              const def = asLocale((await live.current.api.getSettings()).settings.defaultLanguage);
              // a language the user switched to while the company default was being read is their own choice (saved by the effect below) and is never overridden
              if (!cancelled && def && live.current.locale === before) { known.current = def; if (def !== live.current.locale) live.current.setLocale(def, { remember: false }); }
            } catch { /* not readable: the installer default stays */ }
          }
        }
      }
      if (!cancelled) setLoadedFor(userId);
    }).finally(() => { if (!cancelled) onSettledRef.current?.(userId); });
    const limit = setTimeout(() => onSettledRef.current?.(userId), settleMs);   // a slow server never keeps the shell away
    return () => { cancelled = true; clearTimeout(limit); };
  }, [sync, userId, auth.companyId, locked]);

  // The session gate reopened (lock resumed, company switch done): changes that were refused meanwhile are sent now.
  useEffect(() => { if (sync && userId && !locked) void sync.flush(); }, [sync, userId, locked]);

  // Sign-out / session end: forget the user (server rows and the device language key are untouched; the cache itself is cleared by the session provider).
  useEffect(() => { if (!userId) { known.current = undefined; startLocale.current = undefined; if (sync) { const back = deviceLocale() ?? baseLocale.current; if (back && back !== live.current.locale) live.current.setLocale(back, { remember: false }); } /* the language a rule or the previous user applied does not carry over to the next user */ setLoadedFor(null); onSettledRef.current?.(null); } }, [userId]);

  // A language chosen by the user is saved (debounced by the store); a language the rules applied is not.
  useEffect(() => {
    if (!sync || !userId || loadedFor !== userId || known.current === undefined || known.current === locale || !asLocale(locale)) return;
    known.current = locale;
    sync.set(PREFERENCE_KEYS.language, locale);
  }, [sync, userId, loadedFor, locale]);

  // Closing the window or hiding the page sends what is pending (best effort).
  useEffect(() => {
    if (!sync) return;
    const flush = () => { void sync.flush(); };
    const hidden = () => { if (document.visibilityState === "hidden") flush(); };
    window.addEventListener("pagehide", flush);
    document.addEventListener("visibilitychange", hidden);
    return () => { window.removeEventListener("pagehide", flush); document.removeEventListener("visibilitychange", hidden); };
  }, [sync]);

  return null;
}
