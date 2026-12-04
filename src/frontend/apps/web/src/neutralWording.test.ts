import { readdirSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";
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

const files = (dir: string, re: RegExp): string[] => readdirSync(dir).flatMap((f) => { const p = join(dir, f); return statSync(p).isDirectory() ? files(p, re) : re.test(f) && !/\.test\./.test(f) ? [p] : []; });
const hitsIn = (text: string, label: string) => banned.filter((re) => re.test(text)).map((re) => `${label} matches ${re}`);
const WEB = __dirname;
const REPORTING = join(__dirname, "../../../../backend/Hasm.Infrastructure/Reporting");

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

  it("learning, assistant and preview sources (whole files) contain no banned name", () => {
    const targets = [...files(join(WEB, "learning"), /\.tsx?$/), ...files(join(WEB, "previews"), /\.tsx?$/)];
    expect(targets.length).toBeGreaterThan(20);
    expect(targets.flatMap((f) => hitsIn(readFileSync(f, "utf8"), f))).toEqual([]);
  });

  it("text written into exported files (string literals of the report renderers) contains no banned name", () => {
    const targets = files(REPORTING, /\.cs$/);
    expect(targets.length).toBeGreaterThan(3);
    const literals = (t: string) => (t.match(/"(?:[^"\\\n]|\\.)*"/g) ?? []).join("\n");
    expect(targets.flatMap((f) => hitsIn(literals(readFileSync(f, "utf8")), f))).toEqual([]);
  });

  it("the scanners detect a banned name (mutation check)", () => {
    expect(hitsIn("export to Excel", "x")).not.toEqual([]);
    expect(hitsIn('Row(() => Text(w, 1, "Excel cannot hold"))', "x")).not.toEqual([]);
    expect(hitsIn("export a spreadsheet (XLSX)", "x")).toEqual([]);
  });
});
