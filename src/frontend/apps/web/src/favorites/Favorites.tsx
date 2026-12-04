import { PREFERENCE_KEYS, useI18n, useKeepInViewport, usePreferenceStore, usePreferenceVersion } from "@hasm/ui";
import { useCallback, useEffect, useId, useMemo, useRef, useState, type KeyboardEvent } from "react";
import { EMPTY_FAVORITES, MAX_FAVORITES, clearRecents, isEmptyFavorites, pageIdOf, pathOf, readFavorites, recordRecent, toggleFavorite, type FavoritesState } from "./favoritesModel";

/** The pages a user may open now: route path -> label, taken from the permission-filtered navigation menu (so a stored id never reveals or opens a page the user cannot use). */
export type PageLabels = ReadonlyMap<string, string>;

function useFavoritesState(route: string, pages: PageLabels) {
  const store = usePreferenceStore();
  const version = usePreferenceVersion();
  const [state, setState] = useState<FavoritesState>(() => { try { return readFavorites(store?.get(PREFERENCE_KEYS.favorites)); } catch { return EMPTY_FAVORITES; } });
  const ref = useRef(state);
  const commit = useCallback((next: FavoritesState) => {
    if (next === ref.current) return;
    ref.current = next;
    setState(next);
    try { if (isEmptyFavorites(next)) store?.remove(PREFERENCE_KEYS.favorites); else store?.set(PREFERENCE_KEYS.favorites, next); } catch { /* best effort */ }
  }, [store]);
  // The server answer after sign-in, or another user's cache wiped at sign-out/user switch: read again.
  useEffect(() => {
    if (version === 0) return;
    let next = EMPTY_FAVORITES;
    try { next = readFavorites(store?.get(PREFERENCE_KEYS.favorites)); } catch { /* none */ }
    ref.current = next; setState(next);
  }, [version, store]);
  // Record the page being shown (only pages this user may open).
  const permitted = pages.has(route);
  useEffect(() => {
    const id = pageIdOf(route);
    if (permitted && id) commit(recordRecent(ref.current, id));
  }, [route, permitted, commit]);
  return { state, commit };
}

/** Header control (W2-S4): a star that adds/removes the current page, and a Favorites menu listing favorites and recent pages. Presentation only; opening a page goes through the normal route guard. */
export function FavoritesControl({ route, pages, onOpen }: { route: string; pages: PageLabels; onOpen: (path: string) => void }) {
  const { t } = useI18n();
  const { state, commit } = useFavoritesState(route, pages);
  const [open, setOpen] = useState(false);
  const root = useRef<HTMLSpanElement>(null);
  const btn = useRef<HTMLButtonElement>(null);
  const menuId = useId();

  const show = useMemo(() => {
    const pick = (ids: string[]) => ids.map((id) => ({ id, path: pathOf(id) })).filter((x) => pages.has(x.path)).map((x) => ({ ...x, label: pages.get(x.path)! }));
    return { favorites: pick(state.favorites), recents: pick(state.recents) };
  }, [state, pages]);

  useEffect(() => {
    if (!open) return;
    const down = (e: MouseEvent) => { if (!root.current?.contains(e.target as Node)) setOpen(false); };
    document.addEventListener("mousedown", down);
    return () => document.removeEventListener("mousedown", down);
  }, [open]);

  const currentId = pageIdOf(route);
  const canStar = pages.has(route) && currentId !== null;
  const starred = canStar && state.favorites.includes(currentId!);
  const canSee = (id: string) => pages.has(pathOf(id));
  const full = !starred && state.favorites.length >= MAX_FAVORITES && state.favorites.every(canSee);

  const list = useRef<HTMLDivElement>(null);
  useKeepInViewport(list, open);
  const entries = (): HTMLElement[] => Array.from(root.current?.querySelectorAll<HTMLElement>("[role='menuitem']:not([aria-disabled='true'])") ?? []);
  const openMenu = (focus: "first" | "last") => { setOpen(true); requestAnimationFrame(() => { const e = entries(); (focus === "first" ? e[0] : e[e.length - 1])?.focus(); }); };
  const close = (returnFocus: boolean) => { setOpen(false); if (returnFocus) btn.current?.focus(); };
  const onButtonKey = (e: KeyboardEvent<HTMLButtonElement>) => {
    if (e.key === "Escape" && open) { e.preventDefault(); close(true); }
    else if (e.key === "ArrowDown") { e.preventDefault(); openMenu("first"); }
    else if (e.key === "ArrowUp") { e.preventDefault(); openMenu("last"); }
  };
  const onMenuKey = (e: KeyboardEvent<HTMLDivElement>) => {
    const list = entries();
    const i = list.indexOf(document.activeElement as HTMLElement);
    const go = (n: number) => { e.preventDefault(); list[(n + list.length) % list.length]?.focus(); };
    if (e.key === "Escape") { e.preventDefault(); e.stopPropagation(); close(true); }
    else if (e.key === "ArrowDown") go(i + 1);
    else if (e.key === "ArrowUp") go(i - 1);
    else if (e.key === "Home") go(0);
    else if (e.key === "End") go(list.length - 1);
    else if (e.key === "Tab") close(false);
  };
  const item = (x: { id: string; path: string; label: string }, kind: string) => (
    <button key={`${kind}:${x.id}`} type="button" role="menuitem" className="view-menu-item" tabIndex={-1} data-testid={`fav-${kind}-${x.id}`} aria-current={x.path === route ? "page" : undefined}
      onClick={() => { close(true); onOpen(x.path); }}>{x.label}</button>
  );

  return (
    <span className="view-menu fav-control" ref={root}>
      <button type="button" className="ghost fav-star" data-testid="fav-toggle" aria-pressed={starred} disabled={!canStar || full} aria-label={starred ? t("fav.remove") : full ? t("fav.limit") : t("fav.add")} title={starred ? t("fav.remove") : full ? t("fav.limit") : t("fav.add")}
        onClick={() => { if (currentId) commit(toggleFavorite(state, currentId, canSee)); }}><span aria-hidden="true">{starred ? "★" : "☆"}</span></button>
      <button ref={btn} type="button" className="ghost view-menu-button" data-testid="fav-button" aria-haspopup="menu" aria-expanded={open} aria-controls={open ? menuId : undefined}
        onClick={() => (open ? close(false) : openMenu("first"))} onKeyDown={onButtonKey}>{t("fav.menu")}<span aria-hidden="true"> ▾</span></button>
      {open && (
        <div ref={list} id={menuId} role="menu" className="view-menu-list" data-testid="fav-menu" aria-label={t("fav.list")} onKeyDown={onMenuKey}>
          <div role="group" aria-label={t("fav.favorites")}>
            <div className="fav-heading" aria-hidden="true">{t("fav.favorites")}</div>
            {show.favorites.length === 0 ? <div role="menuitem" aria-disabled="true" className="view-menu-item fav-empty" data-testid="fav-none">{t("fav.none")}</div> : show.favorites.map((x) => item(x, "page"))}
          </div>
          <div role="group" aria-label={t("fav.recents")}>
            <div className="fav-heading" aria-hidden="true">{t("fav.recents")}</div>
            {show.recents.length === 0 ? <div role="menuitem" aria-disabled="true" className="view-menu-item fav-empty" data-testid="fav-recents-none">{t("fav.recents_none")}</div> : show.recents.map((x) => item(x, "recent"))}
            {show.recents.length > 0 && <button type="button" role="menuitem" className="view-menu-item" tabIndex={-1} data-testid="fav-clear-recents" onClick={() => { commit(clearRecents(state)); close(true); }}>{t("fav.clear_recents")}</button>}
          </div>
        </div>
      )}
    </span>
  );
}
