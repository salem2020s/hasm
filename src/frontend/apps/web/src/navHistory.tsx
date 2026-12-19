import { useI18n } from "@hasm/ui";
import { useEffect, useState } from "react";
import { navigate } from "./router";

/**
 * QA-034: one shared "Back" for child, detail, edit and report screens. The router records every visited route WITH its query (so the report kind/tab, filters carried in the address and
 * the selected tab come back) in sessionStorage; Back returns to the nearest earlier entry whose PATH differs from the current one (a tab or query change on the same screen is not a "caller"),
 * or to the screen's declared fallback when the user arrived directly. Navigation goes through `navigate()`, so the unsaved-changes blocker still asks first. State that lives only in
 * component memory (typed-but-unapplied filters, scroll, page number) is not stored here: a screen that wants it restored must keep it in the address or its own storage (recorded adopter task).
 */
const KEY = "hasm.nav.history";
const MAX = 40;
const pathOf = (hash: string) => { const i = hash.indexOf("?"); return i < 0 ? hash : hash.slice(0, i) || "/"; };

function read(): string[] {
  try { const v = JSON.parse(sessionStorage.getItem(KEY) ?? "[]") as unknown; return Array.isArray(v) ? v.filter((x): x is string => typeof x === "string") : []; } catch { return []; }
}
function write(list: string[]): void { try { sessionStorage.setItem(KEY, JSON.stringify(list.slice(-MAX))); } catch { /* storage unavailable: Back then uses the fallback */ } }

/** Called by the router for every route the user was allowed to reach (hash text without `#`, query included). */
export function recordRoute(hash: string): void {
  const list = read();
  if (list[list.length - 1] === hash) return;
  const at = list.lastIndexOf(hash);
  write(at >= 0 ? list.slice(0, at + 1) : [...list, hash]); // returning to an earlier entry (Back or the browser's Back) trims the entries after it
}

/** The route Back leads to from `currentHash`, or null when the user has no earlier different screen in this session. */
export function previousRoute(currentHash: string): string | null {
  const list = read();
  const here = pathOf(currentHash);
  for (let i = list.length - 1; i >= 0; i--) if (pathOf(list[i]!) !== here) return list[i]!;
  return null;
}

export function resetRouteHistory(): void { write([]); }

const currentHash = () => (typeof window === "undefined" ? "/" : window.location.hash.replace(/^#/, "") || "/");

/** The Back button (label "Back"/"رجوع"). Always rendered where used: with no recorded caller it goes to `fallback` (the screen's natural parent), never silently Home. */
export function BackButton({ fallback, testId = "nav-back" }: { fallback: string; testId?: string }) {
  const { t } = useI18n();
  const [, bump] = useState(0);
  useEffect(() => { const on = () => bump((n) => n + 1); window.addEventListener("hashchange", on); return () => window.removeEventListener("hashchange", on); }, []);
  return <button type="button" data-testid={testId} onClick={() => navigate(previousRoute(currentHash()) ?? fallback)}>{t("u19rep.back")}</button>;
}
