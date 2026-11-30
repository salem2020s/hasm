import { describe, expect, it } from "vitest";
import { EMPTY_FAVORITES, MAX_FAVORITES, MAX_RECENTS, pageIdOf, pathOf, readFavorites, recordRecent, toggleFavorite } from "./favoritesModel";

describe("favorites helpers (W2-S4)", () => {
  it("converts route paths to server-safe page ids and back", () => {
    expect(pageIdOf("/")).toBe("home");
    expect(pageIdOf("/accounting/journal")).toBe("accounting:journal");
    expect(pathOf("accounting:journal")).toBe("/accounting/journal");
    expect(pathOf("home")).toBe("/");
    expect(pageIdOf("/a b")).toBeNull();
  });
  it("toggles, caps favorites and keeps recents unique, newest first, capped", () => {
    let s = toggleFavorite(EMPTY_FAVORITES, "a");
    expect(s.favorites).toEqual(["a"]);
    expect(toggleFavorite(s, "a").favorites).toEqual([]);
    for (let i = 0; i < MAX_FAVORITES + 5; i++) s = toggleFavorite(s, `p${i}`);
    expect(s.favorites).toHaveLength(MAX_FAVORITES);
    let r = EMPTY_FAVORITES;
    for (let i = 0; i < MAX_RECENTS + 3; i++) r = recordRecent(r, `p${i}`);
    expect(r.recents).toHaveLength(MAX_RECENTS);
    expect(r.recents[0]).toBe(`p${MAX_RECENTS + 2}`);
    expect(recordRecent(r, "p5").recents[0]).toBe("p5");
    expect(recordRecent(r, "p5").recents.filter((x) => x === "p5")).toHaveLength(1);
    expect(recordRecent(r, r.recents[0]!)).toBe(r);
  });
  it("treats stored data as untrusted", () => {
    expect(readFavorites({ favorites: ["a", "a", 5, "x y", "ok:1"], recents: "no" })).toEqual({ favorites: ["a", "ok:1"], recents: [] });
    expect(readFavorites(null)).toEqual(EMPTY_FAVORITES);
  });
  it("reads at most 8 recents and 30 favorites", () => {
    const many = Array.from({ length: 50 }, (_, i) => `p${i}`);
    const r = readFavorites({ favorites: many, recents: many });
    expect(r.favorites).toHaveLength(MAX_FAVORITES);
    expect(r.recents).toHaveLength(MAX_RECENTS);
  });
  it("at the cap, invisible favorites are dropped to make room; with none invisible the cap holds", () => {
    const full = { favorites: Array.from({ length: MAX_FAVORITES }, (_, i) => `p${i}`), recents: [] };
    expect(toggleFavorite(full, "new")).toBe(full);
    const next = toggleFavorite(full, "new", (id) => id !== "p3");
    expect(next.favorites).toHaveLength(MAX_FAVORITES);
    expect(next.favorites).not.toContain("p3");
    expect(next.favorites.at(-1)).toBe("new");
  });
});
