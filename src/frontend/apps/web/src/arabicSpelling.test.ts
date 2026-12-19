import { describe, expect, it } from "vitest";
import { catalog } from "./messages";

/** QA-S01: the Arabic word for "settings" is إعدادات (hamza below). Known misspellings must never reach a catalog value. */
const MISSPELLED = [/أعدادات/, /اعدادات/, /الاعدادات/, /إعدادت/, /اعدادت/];

describe("Arabic catalog spelling (QA-S01)", () => {
  it("contains no known misspelling of إعدادات", () => {
    const bad = Object.entries(catalog.ar).filter(([, v]) => typeof v === "string" && MISSPELLED.some((re) => re.test(v))).map(([k]) => k);
    expect(bad).toEqual([]);
  });
  it("the Settings navigation label is spelled correctly", () => {
    expect(catalog.ar["nav.system_settings"]).toBe("الإعدادات");
  });
});
