import type { SettingsResponse } from "@hasm/api-client";
import { useEffect, useRef, useState } from "react";
import { useAuth } from "./auth";
import { DEFAULT_FORMAT, type DisplayFormat } from "./format";

/**
 * The company's display format (date format, numerals, business time zone). Reading the settings needs `company.settings.view`;
 * without it, or while loading, the documented defaults apply. Display only: nothing here writes or alters stored values.
 */
// The settings are fetched ONCE per user and company session and shared by every screen (not refetched when the session is re-established after an expiry, D-236);
// a settings save invalidates the cache. Display only.
const cache = new Map<string, SettingsResponse>();
const inflight = new Map<string, Promise<SettingsResponse>>();
export function invalidateDisplayFormat(): void { cache.clear(); inflight.clear(); }

export function useDisplayFormat(): { format: DisplayFormat; settings: SettingsResponse | null } {
  const auth = useAuth();
  const key = auth.user && auth.companyId ? `${auth.user.id}:${auth.companyId}` : null;
  const allowed = auth.can("company.settings.view");
  const [settings, setSettings] = useState<SettingsResponse | null>(key ? cache.get(key) ?? null : null);
  const api = useRef(auth.api);
  api.current = auth.api;
  const onError = useRef(auth.handleError);
  onError.current = auth.handleError;
  useEffect(() => {
    if (!key || !allowed) return;
    const hit = cache.get(key);
    if (hit) { setSettings(hit); return; }
    let live = true;
    let p = inflight.get(key);
    if (!p) { p = api.current.getSettings(); inflight.set(key, p); }
    p.then((r) => { cache.set(key, r); inflight.delete(key); if (live) setSettings(r); }, (e) => { inflight.delete(key); onError.current(e); });
    return () => { live = false; };
  }, [key, allowed]);
  const format = settings
    ? { dateFormat: settings.settings.dateFormat, numeralSystem: settings.settings.numeralSystem, timeZone: settings.settings.timeZone }
    : DEFAULT_FORMAT;
  return { format, settings };
}
