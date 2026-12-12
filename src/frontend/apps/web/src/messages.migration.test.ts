import { describe, expect, it } from "vitest";
import { catalog } from "./messages";
import { migrationAr, migrationEn } from "./messages.migration";

describe("migration analysis texts (Phase 3.27 M2a)", () => {
  it("have identical keys in Arabic and English", () => {
    expect(Object.keys(migrationAr).sort()).toEqual(Object.keys(migrationEn).sort());
  });
  it("use the glossary term for items (المادة), never the singular variant الصنف or the forbidden الأصناف, in any Arabic text", () => {
    for (const [k, text] of Object.entries(catalog.ar)) expect(text, k).not.toMatch(/الصنف|الأصناف/);
  });
  it("are merged into the main catalog", () => {
    for (const k of Object.keys(migrationAr)) { expect(catalog.ar[k]).toBe(migrationAr[k]); expect(catalog.en[k]).toBe(migrationEn[k]); }
  });
});
