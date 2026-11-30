/**
 * Favorites and recents (Workspace plan W2-S4, D-296/D-297/D-301): pure helpers. Only PAGE ids are stored (never record ids, names or amounts), through the per-user preference store
 * (server preference `favorites`, global scope, kinds "page" and "recent"). A stored id is only a hint: it is shown only when the page is in the current user's permission-filtered menu.
 */
export interface FavoritesState { favorites: string[]; recents: string[] }
export const MAX_FAVORITES = 30;
export const MAX_RECENTS = 8;
export const EMPTY_FAVORITES: FavoritesState = { favorites: [], recents: [] };

/** Route path -> page id (the server allows `[A-Za-z0-9_.:-]` up to 64): "/" is "home", "/accounting/journal" is "accounting:journal". */
export const pageIdOf = (path: string): string | null => {
  if (path === "/") return "home";
  const id = path.replace(/^\//, "").replace(/\//g, ":");
  return /^[A-Za-z0-9_.:-]{1,64}$/.test(id) && id !== "home" ? id : null;
};
export const pathOf = (id: string): string => (id === "home" ? "/" : `/${id.replace(/:/g, "/")}`);

const clean = (v: unknown, max: number): string[] => {
  if (!Array.isArray(v)) return [];
  const out: string[] = [];
  for (const x of v) if (typeof x === "string" && /^[A-Za-z0-9_.:-]{1,64}$/.test(x) && !out.includes(x)) out.push(x);
  return out.slice(0, max);
};
/** A store is untrusted input: anything that is not the expected shape is dropped. */
export function readFavorites(raw: unknown): FavoritesState {
  const o = raw && typeof raw === "object" && !Array.isArray(raw) ? (raw as Record<string, unknown>) : {};
  return { favorites: clean(o.favorites, MAX_FAVORITES), recents: clean(o.recents, MAX_RECENTS) };
}
export const isEmptyFavorites = (s: FavoritesState) => s.favorites.length === 0 && s.recents.length === 0;

/** At the cap, favorites the user cannot see (`canSee` false: page not permitted here) are dropped oldest first to make room, so invisible entries never block adding; with nothing to drop the state is unchanged. */
export function toggleFavorite(s: FavoritesState, id: string, canSee: (id: string) => boolean = () => true): FavoritesState {
  if (s.favorites.includes(id)) return { ...s, favorites: s.favorites.filter((x) => x !== id) };
  let favorites = s.favorites;
  if (favorites.length >= MAX_FAVORITES) {
    const hidden = favorites.find((x) => !canSee(x));
    if (hidden === undefined) return s;
    favorites = favorites.filter((x) => x !== hidden);
  }
  return { ...s, favorites: [...favorites, id] };
}
/** Most recent first, no duplicates, at most MAX_RECENTS. Returns the same object when nothing changes (no needless write). */
export function recordRecent(s: FavoritesState, id: string): FavoritesState {
  if (s.recents[0] === id) return s;
  return { ...s, recents: [id, ...s.recents.filter((x) => x !== id)].slice(0, MAX_RECENTS) };
}
export const clearRecents = (s: FavoritesState): FavoritesState => (s.recents.length === 0 ? s : { ...s, recents: [] });
