import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";
import { findLanguage } from "@hasm/ui";
import { catalog } from "./messages";
import { NEEDS_LINGUISTIC_REVIEW, pilotDe, WORKBOOK } from "./messages.de.pilot";

const ph = (s: string) => (s.match(/\{\w+\}/g) ?? []).sort().join();

describe("German pilot catalog (not bundled)", () => {
  it("only uses keys of the merged English catalog and keeps placeholders identical", () => {
    for (const [k, v] of Object.entries(pilotDe)) {
      expect(catalog.en[k], k).toBeDefined();
      expect(ph(v), k).toBe(ph(catalog.en[k]!));
      expect(v.trim(), k).not.toBe("");
    }
  });
  it("workbook and review lists never share a key; every workbook key's English text is a workbook term", () => {
    expect(Object.keys(WORKBOOK).filter((k) => k in NEEDS_LINGUISTIC_REVIEW)).toEqual([]);
    expect(Object.keys(WORKBOOK).length).toBeGreaterThan(30);
  });
  it("the same English text is never given two different German words inside the workbook list", () => {
    const seen = new Map<string, string>();
    for (const [k, de] of Object.entries(WORKBOOK)) {
      const en = catalog.en[k]!.toLowerCase();
      if (seen.has(en)) expect(de, k).toBe(seen.get(en));
      seen.set(en, de);
    }
  });
  it("stays unbundled until reviewed", () => {
    expect(findLanguage("de")?.bundled).toBe(false);
  });
  it("every WORKBOOK entry is an EXACT match: its English text equals a workbook term (ignoring case) and its German is that term's German (the workbook is read as data only)", () => {
    const psv = readFileSync(join(dirname(fileURLToPath(import.meta.url)), "../../../../../docs/QA/design-enhancement/revision-6/terminology.psv"), "utf8").split("\n").slice(1).filter(Boolean);
    const terms = new Map(psv.map((l) => { const c = l.split("|"); return [c[0]!.trim().toLowerCase(), c[2]!.trim()] as const; }));
    const bad: string[] = [];
    for (const [k, de] of Object.entries(WORKBOOK)) {
      const english = catalog.en[k]!.trim().toLowerCase();
      if (!terms.has(english)) { bad.push(k); continue; }
      expect(de, k).toBe(terms.get(english));
    }
    expect(bad, "WORKBOOK keys whose English is not an exact workbook term").toEqual([]);
  });
});

