import { describe, expect, it } from "vitest";
import { directionOf, FALLBACK_LANGUAGE, LANGUAGE_REGISTRY, type Messages } from "@hasm/ui";
import { catalog } from "./messages";
import { pilotDe } from "./messages.de.pilot";

/**
 * Multilingual QA driven by the language registry (Revision 6). Every registered language MUST appear in CATALOGS (a bundled catalog, or a pilot catalog
 * while `bundled` is false); adding a language to the registry without a catalog here fails the first test, so a future language is covered automatically.
 */
const CATALOGS: Record<string, Messages | undefined> = { ar: catalog.ar, en: catalog.en, de: pilotDe };

/** Values that legitimately equal the English text (names, codes, symbols). A key outside this list with an English-identical value is an untranslated duplicate. */
const IDENTICAL_OK: Record<string, string[]> = {
  ar: ["settings.language.en", "inv.barcode.kind.1", "inv.barcode.kind.2", "inv.barcode.kind.3", "commdoc.paging", "tax.none", "pricing.none", "pr.none", "cashd.account_name", "cashd.unknown_branch"],
  de: ["appName"],
};

const en = catalog.en;
const ph = (s: string): string[] => (s.match(/\{\w+\}/g) ?? ([] as string[])).sort();
const PLURAL = /^(.*)\.(zero|one|two|few|many|other)$/;
const RTL_SCRIPTS = new Set(["ar", "he", "fa", "ur"]);
const nonSource = LANGUAGE_REGISTRY.filter((l) => l.code !== FALLBACK_LANGUAGE);

describe("registry-driven language QA", () => {
  it("every registered language has a catalog entry here, and a bundled one is complete in the sense of having content", () => {
    for (const l of LANGUAGE_REGISTRY) {
      const c = CATALOGS[l.code];
      expect(c, `${l.code} has no catalog in languageQa.test.ts`).toBeDefined();
      if (l.bundled) expect(Object.keys(c!).length, l.code).toBeGreaterThan(100);
    }
    expect(FALLBACK_LANGUAGE).toBe("en");
    expect(LANGUAGE_REGISTRY.find((l) => l.code === "en")?.bundled).toBe(true);
  });

  it("direction metadata agrees with the registry and with the script of the language", () => {
    for (const l of LANGUAGE_REGISTRY) {
      expect(directionOf(l.code), l.code).toBe(l.direction);
      expect(l.direction === "rtl", l.code).toBe(RTL_SCRIPTS.has(l.code));
    }
  });

  for (const l of nonSource) {
    describe(`catalog ${l.code}${l.bundled ? "" : " (pilot, unbundled)"}`, () => {
      const c = () => CATALOGS[l.code]!;

      it("has only keys of the English catalog and no empty text", () => {
        for (const [k, v] of Object.entries(c())) {
          expect(en[k], `${l.code}:${k} missing in English`).toBeDefined();
          expect(v.trim(), `${l.code}:${k} is empty`).not.toBe("");
        }
      });

      it("keeps placeholders (a plural form may drop {count})", () => {
        for (const [k, v] of Object.entries(c())) {
          const want = ph(en[k]!);
          const got = ph(v);
          expect(got.every((p) => want.includes(p)), `${l.code}:${k} has an unknown placeholder`).toBe(true);
          const dropped = want.filter((p) => !got.includes(p));
          const pluralForm = PLURAL.test(k) && dropped.every((p) => p === "{count}");
          expect(dropped.length === 0 || pluralForm, `${l.code}:${k} drops ${dropped.join()}`).toBe(true);
        }
      });

      it("has no untranslated duplicate of the English text", () => {
        const ok = new Set(IDENTICAL_OK[l.code] ?? []);
        const dup = Object.entries(c()).filter(([k, v]) => v === en[k] && !ok.has(k)).map(([k]) => k);
        expect(dup).toEqual([]);
      });

      it("plural families are either invariant (other only) or cover every CLDR category of the language", () => {
        const cats = new Intl.PluralRules(l.code).resolvedOptions().pluralCategories;
        const fam = new Map<string, Set<string>>();
        for (const k of Object.keys(c())) { const m = PLURAL.exec(k); if (m) fam.set(m[1]!, (fam.get(m[1]!) ?? new Set()).add(m[2]!)); }
        const bad = [...fam].filter(([, have]) => !have.has("other") || (have.size > 1 && !cats.every((x) => have.has(x)))).map(([f]) => f);
        expect(bad).toEqual([]);
      });
    });
  }
});
