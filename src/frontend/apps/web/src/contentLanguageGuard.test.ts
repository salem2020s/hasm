import { readdirSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { contentLanguageOf, formatLocaleOf } from "@hasm/ui";

/** D-424: screens must not compare the interface `locale` with "ar"/"en" to choose a data name or an export language (a third interface language such as German would get the wrong one); use `contentLanguageOf(locale)`. */
const ALLOWED = new Set([
  "pages/CashAccounts.tsx", // pending conversion: PR 501 edits this file (follow-up)
]);
const walk = (d: string): string[] => readdirSync(d).flatMap((n) => { const p = join(d, n); return statSync(p).isDirectory() ? walk(p) : [p]; });

describe("content language (D-424)", () => {
  it("maps any non-Arabic interface language to English content", () => {
    expect(contentLanguageOf("ar")).toBe("ar");
    expect(contentLanguageOf("en")).toBe("en");
    expect(contentLanguageOf("de")).toBe("en");
    expect(contentLanguageOf(undefined)).toBe("en");
  });
  it("no source file compares locale with a literal language", () => {
    const root = __dirname;
    const bad = walk(root)
      .filter((f) => /\.(ts|tsx)$/.test(f) && !/\.test\.tsx?$/.test(f))
      .filter((f) => !ALLOWED.has(f.slice(root.length + 1).replace(/\\/g, "/")))
      .filter((f) => /\blocale\s*[!=]==?\s*["'](en|ar|de)["']/.test(readFileSync(f, "utf8")));
    expect(bad).toEqual([]);
  });
  it("formatLocaleOf keeps ar and en Intl output byte-identical and maps other languages to English formats (D-426)", () => {
    const d = new Date(Date.UTC(2026, 2, 5, 14, 30));
    const fmt = (tag: string) => d.toLocaleString(tag, { dateStyle: "medium", timeStyle: "short", timeZone: "UTC" });
    expect(formatLocaleOf("ar")).toBe("ar");
    expect(fmt(formatLocaleOf("ar"))).toBe(fmt("ar"));
    expect(fmt(formatLocaleOf("en"))).toBe(fmt("en"));
    expect(fmt(formatLocaleOf("de"))).toBe(fmt("en"));
  });
  it("no source file hard-codes an ar/en Intl locale for dates or numbers", () => {
    const root = __dirname;
    const bad = walk(root)
      .filter((f) => /\.(ts|tsx)$/.test(f) && !/\.test\.tsx?$/.test(f))
      .filter((f) => /(toLocale(Date|Time)?String|Intl\.(DateTimeFormat|NumberFormat))\(\s*["'](ar|en)["']/.test(readFileSync(f, "utf8")));
    expect(bad).toEqual([]);
  });
});
