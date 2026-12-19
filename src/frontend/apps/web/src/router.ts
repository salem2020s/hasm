import { useEffect, useState } from "react";
import { recordRoute } from "./navHistory";

/**
 * Minimal hash router: `#/company/details`. Hash routing needs no server rewrite rules, so the SAME build works as the shared web
 * application and inside the Tauri window (no separate frontend architecture for desktop).
 */
const rawHash = () => (typeof window === "undefined" ? "/" : window.location.hash.replace(/^#/, "") || "/");
/** The route PATH: an optional `?query` after the path (a deep link such as `/company/imports?adapter=parties`) is not part of the route, so route matching and the unsaved-changes blocker see the path only. */
const pathOf = (hash: string) => { const i = hash.indexOf("?"); return i < 0 ? hash : hash.slice(0, i) || "/"; };
const current = () => pathOf(rawHash());

/** The query parameters of the current hash route (read-only; a screen decides which values it accepts and ignores the rest). */
export function routeSearch(): URLSearchParams {
  const hash = rawHash();
  const i = hash.indexOf("?");
  return new URLSearchParams(i < 0 ? "" : hash.slice(i + 1));
}

export function useRouteSearch(): URLSearchParams {
  const [search, setSearch] = useState(routeSearch);
  useEffect(() => {
    const on = () => setSearch(routeSearch());
    window.addEventListener("hashchange", on);
    return () => window.removeEventListener("hashchange", on);
  }, []);
  return search;
}

/**
 * Navigation blocker used by the unsaved-changes safeguard. While it reports a destination as blocked, in-app navigation (navigate()) and
 * browser navigation (Back/Forward, typed hash) do NOT leave the current page: the user is asked first, and `request` receives the action
 * that performs the navigation if (and only if) they choose to discard their changes.
 */
export interface NavigationBlocker { isBlocked(to: string): boolean; request(proceed: () => void): void }
let blocker: NavigationBlocker | null = null;
export function setNavigationBlocker(b: NavigationBlocker | null): void { blocker = b; }

let approved = current(); // the last route the user was allowed to be on

export function useRoute(): string {
  const [route, setRoute] = useState(current);
  useEffect(() => {
    recordRoute(rawHash());
    const on = () => {
      const raw = rawHash();
      const to = pathOf(raw);
      if (to !== approved && blocker?.isBlocked(to)) {
        // Put the address back (a replace, so no extra history entry) and ask; the page and its unsaved edits stay untouched.
        window.location.replace(`#${approved}`);
        blocker.request(() => { approved = to; window.location.hash = raw; });
        return;
      }
      approved = to;
      recordRoute(raw);
      setRoute(to);
    };
    window.addEventListener("hashchange", on);
    return () => window.removeEventListener("hashchange", on);
  }, []);
  return route;
}

export function navigate(path: string): void {
  const to = pathOf(path);
  if (to !== approved && blocker?.isBlocked(to)) {
    blocker.request(() => { approved = to; window.location.hash = path; });
    return;
  }
  window.location.hash = path;
}
