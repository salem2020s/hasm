import { describe, expect, it } from "vitest";
import { catalog } from "./messages";

// HASM keeps an independent identity (owner rule of 2026-12-03): no third-party product, trademark or competing accounting software
// name in any user-visible text. The list lives ONLY here; it scans the message catalogs (both locales), nothing else.
// Neutral wording to use instead: "spreadsheet (XLSX)" / "جدول بيانات (XLSX)", "XLSX file", "word-processing document".
const banned: RegExp[] = [
  /excel/i, /\bms[ -]?word\b/i, /microsoft/i, /office\s?365/i, /quickbooks?/i, /\bxero\b/i, /\bzoho\b/i, /\bodoo\b/i, /netsuite/i,
  /peachtree/i, /freshbooks/i, /\bsage\s?(50|100|200|300|x3|intacct)\b/i, /\btally\s?prime\b/i, /\bsap\s?(b1|business)\b/i, /dynamics\s?365/i,
  /[إا]كسل/, /[إا]كسيل/, /كويك\s?بوكس/, /مايكروسوفت/,
];

describe("neutral, vendor-independent wording", () => {
  it("no catalog text (Arabic or English) names a third-party product or trademark", () => {
    const hits: string[] = [];
    for (const lang of ["ar", "en"] as const)
      for (const [k, v] of Object.entries(catalog[lang])) for (const re of banned) if (re.test(v)) hits.push(`${lang}:${k} matches ${re}`);
    expect(hits).toEqual([]);
  });

  it("the scanned catalogs are not empty (the scan cannot pass vacuously)", () => {
    expect(Object.keys(catalog.en).length).toBeGreaterThan(1000);
    expect(Object.keys(catalog.ar).length).toBeGreaterThan(1000);
  });
});
