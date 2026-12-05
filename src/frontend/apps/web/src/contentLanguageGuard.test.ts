import { readdirSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { contentLanguageOf, formatLocaleOf } from "@hasm/ui";

/** D-424: screens must not compare the interface `locale` with "ar"/"en" to choose a data name or an export language (a third interface language such as German would get the wrong one); use `contentLanguageOf(locale)`. */
const ALLOWED = new Set<string>([]);
const walk = (d: string): string[] => readdirSync(d).flatMap((n) => { const p = join(d, n); return statSync(p).isDirectory() ? walk(p) : [p]; });

/** The detectors, kept as data so a mutation test can prove they bite. A "locale-like" name is `locale`, `xxxLocale` or `i18n.locale`; a literal is "ar", "en" or "de". */
const LITERAL = `["'](?:en|ar|de)["']`;
const LOCALE_NAME = `(?:[A-Za-z_$][\\w$]*\\.)?(?:[A-Za-z_$][\\w$]*)?[lL]ocale`;
export const LOCALE_COMPARISON = new RegExp(`(?:\\b${LOCALE_NAME}\\s*[!=]==?\\s*${LITERAL}|${LITERAL}\\s*[!=]==?\\s*${LOCALE_NAME}\\b)`);
/** Any ar/en literal inside the FIRST argument of an Intl or toLocale call (covers ternaries such as `locale === "ar" ? "ar" : "en"`, template choices and plain literals). */
export const INTL_LITERAL = new RegExp(`(?:toLocale(?:Date|Time)?String|Intl\\.(?:DateTimeFormat|NumberFormat|PluralRules|Collator|ListFormat|RelativeTimeFormat))\\(\\s*[^,)]*${"[\"'](?:ar|en)[\"']"}`);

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
      .filter((f) => LOCALE_COMPARISON.test(readFileSync(f, "utf8")));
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
      .filter((f) => INTL_LITERAL.test(readFileSync(f, "utf8")));
    expect(bad).toEqual([]);
  });
  it("the detectors bite: reversed comparisons, other variable names and ternaries in Intl arguments are caught; the helper forms are not", () => {
    for (const bad of ['locale === "en"', 'locale !== "ar"', '"en" === locale', "'ar' == locale", 'uiLocale === "ar"', 'i18n.locale === "en"', 'x ? "ar" === i18n.locale : 0']) expect(LOCALE_COMPARISON.test(bad), bad).toBe(true);
    for (const bad of ['d.toLocaleString("ar")', 'new Intl.DateTimeFormat(locale === "ar" ? "ar" : "en", {', 'n.toLocaleDateString(locale === "en" ? "en-GB" : "ar")', "new Intl.NumberFormat('en', {", 'new Intl.PluralRules(isAr ? "ar" : "en")']) expect(INTL_LITERAL.test(bad), bad).toBe(true);
    for (const good of ['contentLanguageOf(locale) === "en"', 'formatLocaleOf(locale) === "ar"', 'const locale = useX()', 'lang === "ar" ? "rtl" : "ltr"']) expect(LOCALE_COMPARISON.test(good), good).toBe(false);
    for (const good of ['d.toLocaleString(formatLocaleOf(locale), { dateStyle: "medium" })', 'new Intl.DateTimeFormat(tag, { month: "long" })', 'x.toLocaleString()']) expect(INTL_LITERAL.test(good), good).toBe(false);
  });
});
