import { describe, expect, it } from "vitest";
import { findLanguage } from "@hasm/ui";
import { baseEn } from "./messages.base";
import { pilotDe } from "./messages.de.pilot";

describe("German pilot catalog (not bundled)", () => {
  it("only uses keys that exist in English and keeps placeholders identical", () => {
    for (const [k, v] of Object.entries(pilotDe)) {
      expect(baseEn[k], k).toBeDefined();
      const ph = (s: string) => (s.match(/\{\w+\}/g) ?? []).sort().join();
      expect(ph(v), k).toBe(ph(baseEn[k]));
      expect(v.trim()).not.toBe("");
    }
  });
  it("stays unbundled until reviewed", () => {
    expect(findLanguage("de")?.bundled).toBe(false);
  });
});
