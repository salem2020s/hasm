import { describe, expect, it } from "vitest";
import { NAVIGATION_COMMANDS } from "../commands/navigationCommands";
import { DEFAULT_PINS, MAX_PINS, MAX_STORED, effectivePins, readPins, togglePin } from "./model";

describe("pinned commands model (R5-4a)", () => {
  it("absent or malformed storage means the defaults; an explicit empty list stays empty", () => {
    for (const bad of [undefined, null, 5, "x", {}, { v: 2, ids: [] }, { v: 1, ids: "a" }]) expect(effectivePins(bad)).toEqual([...DEFAULT_PINS]);
    expect(effectivePins({ v: 1, ids: [] })).toEqual([]);
  });
  it("reading drops non-strings, bad ids, duplicates and anything beyond the cap", () => {
    expect(readPins({ v: 1, ids: ["go.journal", 4, "BAD ID", "go.journal", "<b>", "view.info"] })).toEqual(["go.journal", "view.info"]);
    expect(readPins({ v: 1, ids: Array.from({ length: 9 }, (_, i) => `go.x${i}`) })).toHaveLength(9);
  });
  it("the stored list is bounded separately from the visible cap", () => {
    expect(readPins({ v: 1, ids: Array.from({ length: 100 }, (_, i) => `go.x${i}`) })).toHaveLength(MAX_STORED);
    expect(MAX_STORED).toBeGreaterThan(MAX_PINS);
  });
  it("toggle keeps chooser order and refuses a seventh pin", () => {
    const cands = ["go.items", "go.journal", "go.accounts", "view.info"];
    expect(togglePin(["view.info"], "go.journal", cands)).toEqual(["go.journal", "view.info"]);
    expect(togglePin(["go.journal"], "go.journal", cands)).toEqual([]);
    const full = ["a", "b", "c", "d", "e", "f"];
    expect(togglePin(full, "g", [...full, "g"])).toEqual(full);
  });
  it("every navigation command id survives reading, including hyphenated ids (F-160)", () => {
    expect(NAVIGATION_COMMANDS.some((c) => c.id.includes("-"))).toBe(true);
    for (const c of NAVIGATION_COMMANDS) expect(readPins({ v: 1, ids: [c.id] })).toEqual([c.id]);
  });
});
