import { readFileSync, readdirSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { readRoutes } from "../screenHarness";
import { ASSISTANCE, CONTENT_LANGS, FEATURES, GLOSSARY, LIMITS, PAGES, getAssistance, pageIdForRoute, resolveLinks, resolveTerms } from "./index";
import type { L, PageAssistance } from "./types";

/** W3-S1 content checks (A15/A29): run in the normal frontend suite and CI. */
const routes = readRoutes();
const routeByPath = new Map(routes.map((r) => [r.path, r]));
const rulePermissions = (path: string) => { const r = routeByPath.get(path); return r ? [r.permission, r.anyScope, ...(r.anyOf ?? [])].filter((p): p is string => !!p) : []; };

/** Every localized leaf of an entry as [label, value]. */
function leaves(a: PageAssistance): [string, string][] {
  const out: [string, string][] = [];
  const add = (label: string, l: L<string | readonly string[]> | undefined) => {
    if (!l) return;
    for (const lang of CONTENT_LANGS) {
      const v = l[lang];
      (Array.isArray(v) ? v : [v]).forEach((s, i) => out.push([`${a.pageId}.${label}.${lang}[${i}]`, s as string]));
    }
  };
  add("what", a.what); add("why", a.why); add("when", a.when); add("how", a.how); add("mistakes", a.mistakes); add("tips", a.tips);
  add("example.title", a.example.title); add("example.story", a.example.story); add("example.effect", a.example.effect); add("details", a.details);
  a.example.lines?.forEach((l, i) => add(`example.lines${i}`, l.account));
  a.related.forEach((r, i) => add(`related${i}`, r.label));
  return out;
}
const hasAllLangs = (v: unknown) => !!v && typeof v === "object" && CONTENT_LANGS.every((l) => l in (v as object));
const scaled = (s: string) => { const [i = "0", f = ""] = s.split("."); return BigInt(i + f.padEnd(4, "0").slice(0, 4)); };

describe("page registry", () => {
  it("has unique page ids and routes", () => {
    expect(new Set(PAGES.map((p) => p.id)).size).toBe(PAGES.length);
    expect(new Set(PAGES.map((p) => p.route)).size).toBe(PAGES.length);
  });
  it("every page route exists in the app route table and its permission is one the route enforces", () => {
    for (const p of PAGES) {
      expect(routeByPath.has(p.route), `${p.id} route ${p.route}`).toBe(true);
      expect(rulePermissions(p.route), `${p.id} permission`).toContain(p.permission);
    }
  });
  it("maps route paths to stable ids", () => {
    expect(pageIdForRoute("/accounting/journal")).toBe("accounting.journal");
    expect(pageIdForRoute("/company/accounts/?x=1")).toBe("company.chart-of-accounts");
    expect(pageIdForRoute("/unknown")).toBeUndefined();
    expect(pageIdForRoute("/accounting/reports")).toBe("accounting.ledger-reports");
    expect(pageIdForRoute("/accounting/statements")).toBe("accounting.financial-statements");
    expect(pageIdForRoute("/company/fiscal-years")).toBe("company.fiscal-calendar");
  });
  it("every page flagged as assistance-required has available content", () => {
    for (const p of PAGES.filter((x) => x.assistanceRequired)) expect(getAssistance(p.id), p.id).toBeDefined();
  });
});

describe("feature map", () => {
  it("has unique ids, valid versions and known editions; pages exist", () => {
    expect(new Set(FEATURES.map((f) => f.id)).size).toBe(FEATURES.length);
    for (const f of FEATURES) {
      expect(f.minVersion, f.id).toMatch(/^\d+\.\d+\.\d+$/);
      expect(f.editions.length, f.id).toBeGreaterThan(0);
      for (const id of f.pageIds) expect(PAGES.some((p) => p.id === id), `${f.id} -> ${id}`).toBe(true);
    }
  });
});

describe("assistance content", () => {
  it("has unique page ids and no content for an unknown page", () => {
    expect(new Set(ASSISTANCE.map((a) => a.pageId)).size).toBe(ASSISTANCE.length);
    for (const a of ASSISTANCE) expect(PAGES.some((p) => p.id === a.pageId), a.pageId).toBe(true);
  });
  it("available only for an implemented feature whose route exists and which lists the page", () => {
    for (const a of ASSISTANCE) {
      const f = FEATURES.find((x) => x.id === a.featureId);
      expect(f, `${a.pageId} feature ${a.featureId}`).toBeDefined();
      expect(f!.pageIds).toContain(a.pageId);
      if (a.availability === "available") {
        expect(f!.implemented, a.pageId).toBe(true);
        expect(routeByPath.has(PAGES.find((p) => p.id === a.pageId)!.route), a.pageId).toBe(true);
      }
      expect(a.appliesFrom).toMatch(/^\d+\.\d+\.\d+$/);
      expect(a.sources.length, `${a.pageId} sources`).toBeGreaterThan(0);
    }
  });
  it("has every required field in every language, none empty", () => {
    for (const a of ASSISTANCE) {
      for (const key of ["what", "why", "when", "how", "mistakes", "tips"] as const) expect(hasAllLangs(a[key]), `${a.pageId}.${key}`).toBe(true);
      for (const key of ["title", "story"] as const) expect(hasAllLangs(a.example[key]), `${a.pageId}.example.${key}`).toBe(true);
      if (a.example.effect) expect(hasAllLangs(a.example.effect)).toBe(true);
      if (a.details) expect(hasAllLangs(a.details)).toBe(true);
      for (const lang of CONTENT_LANGS) { expect(a.how[lang].length, `${a.pageId}.how.${lang}`).toBeGreaterThan(0); expect(a.mistakes[lang].length).toBeGreaterThan(0); expect(a.tips[lang].length).toBeGreaterThan(0); }
      for (const [label, v] of leaves(a)) expect(v.trim().length, label).toBeGreaterThan(0);
      for (const lang of CONTENT_LANGS) {
        expect(a.how[lang].length, `${a.pageId} how counts`).toBe(a.how[CONTENT_LANGS[0]].length);
        expect(a.mistakes[lang].length).toBe(a.mistakes[CONTENT_LANGS[0]].length);
        expect(a.tips[lang].length).toBe(a.tips[CONTENT_LANGS[0]].length);
        expect((a.details?.[lang].length ?? 0)).toBe(a.details?.[CONTENT_LANGS[0]].length ?? 0);
      }
    }
  });
  it("has Arabic text in ar and Latin text in en (no swapped or untranslated copy)", () => {
    for (const a of ASSISTANCE) for (const [label, v] of leaves(a)) {
      if (label.includes(".ar[")) expect(/[؀-ۿ]/.test(v), label).toBe(true);
      if (label.includes(".en[")) { expect(/[A-Za-z]/.test(v), label).toBe(true); expect(/[؀-ۿ]/.test(v), label).toBe(false); }
    }
  });
  it("keeps the default text short", () => {
    for (const a of ASSISTANCE) {
      for (const lang of CONTENT_LANGS) {
        for (const k of ["what", "why", "when"] as const) expect(a[k][lang].length, `${a.pageId}.${k}.${lang}`).toBeLessThanOrEqual(LIMITS.short);
        for (const k of ["how", "mistakes", "tips"] as const) {
          expect(a[k][lang].length, `${a.pageId}.${k}.${lang}`).toBeLessThanOrEqual(LIMITS.items);
          for (const s of a[k][lang]) expect(s.length, `${a.pageId}.${k}.${lang}`).toBeLessThanOrEqual(LIMITS.item);
        }
        expect(a.example.story[lang].length).toBeLessThanOrEqual(LIMITS.short);
        expect(a.example.effect?.[lang].length ?? 0).toBeLessThanOrEqual(LIMITS.short);
        expect(a.details?.[lang].length ?? 0).toBeLessThanOrEqual(LIMITS.details);
        for (const s of a.details?.[lang] ?? []) expect(s.length, `${a.pageId}.details.${lang}`).toBeLessThanOrEqual(LIMITS.detail);
      }
    }
  });
  it("references only existing glossary terms and pages; link targets carry a permission the route enforces", () => {
    for (const a of ASSISTANCE) {
      expect(new Set(a.terms).size, `${a.pageId} duplicate terms`).toBe(a.terms.length);
      for (const t of a.terms) expect(GLOSSARY.some((g) => g.id === t), `${a.pageId} term ${t}`).toBe(true);
      expect(resolveTerms(a).length).toBe(a.terms.length);
      const links = resolveLinks(a);
      expect(links.length, `${a.pageId} links`).toBe(a.related.length);
      for (const l of links) {
        expect(l.pageId).not.toBe(a.pageId);
        expect(getAssistance(l.pageId) ?? PAGES.find((p) => p.id === l.pageId), l.pageId).toBeDefined();
        expect(rulePermissions(l.route), `${l.pageId} permission`).toContain(l.permission);
      }
    }
  });
  it("balances every worked example exactly (debits equal credits)", () => {
    let checked = 0;
    for (const a of ASSISTANCE) {
      const lines = a.example.lines;
      if (!lines) continue;
      checked++;
      expect(lines.length, a.pageId).toBeGreaterThanOrEqual(2);
      let d = 0n, c = 0n;
      for (const l of lines) {
        expect((l.debit !== undefined) !== (l.credit !== undefined), `${a.pageId} one side per line`).toBe(true);
        for (const v of [l.debit, l.credit]) if (v !== undefined) expect(v, a.pageId).toMatch(/^\d+(\.\d{1,4})?$/);
        d += l.debit ? scaled(l.debit) : 0n; c += l.credit ? scaled(l.credit) : 0n;
      }
      expect(d, `${a.pageId} debits`).toBe(c);
      expect(d > 0n).toBe(true);
    }
    expect(checked).toBeGreaterThan(0);
  });
});

describe("glossary", () => {
  it("has unique ids and complete, short entries in every language", () => {
    expect(new Set(GLOSSARY.map((g) => g.id)).size).toBe(GLOSSARY.length);
    for (const g of GLOSSARY) for (const lang of CONTENT_LANGS) {
      expect(g.term[lang]?.trim().length, `${g.id}.term.${lang}`).toBeGreaterThan(0);
      expect(g.definition[lang]?.trim().length, `${g.id}.definition.${lang}`).toBeGreaterThan(0);
      expect(g.term[lang].length).toBeLessThanOrEqual(LIMITS.term);
      expect(g.definition[lang].length).toBeLessThanOrEqual(LIMITS.definition);
    }
  });
});

/**
 * Education-product vocabulary (D-285), matched as whole words or phrases only (English plurals included; Arabic with Unicode-aware
 * boundaries and the common one-letter/"ال" prefixes, never as a substring of another word). Ordinary text such as "ordinary course of
 * business", "training room" or "المطالبات" (claims) is NOT matched.
 */
const AR = String.raw`(?<![\p{L}\p{M}])(?:[وبفك]?(?:ال)?|لل|ل)(?:أكاديمية|امتحان(?:ات)?|طالب|طلاب|طلبة|مدرب(?:ون|ين)?|محاكاة|منهج دراسي|دورة تدريبية|دورات تدريبية|اختبارات تعليمية|شهادات التدريب|بيئة تجريبية|تتبع التقدم)(?![\p{L}\p{M}])`;
export const EXCLUDED_TERMS = new RegExp(
  String.raw`\b(?:academy|academies|curricul(?:um|a)|exams?|examinations?|quizz?(?:es)?|certifications?|students?|instructors?|courses|progress tracking|training (?:courses?|sandbox|simulations?)|learning management|simulation environment|sandbox)\b|` + AR, "iu");
const MARKUP = /<\/?[a-z][^>]*>|&[a-z]+;|&#\d+;|javascript:/i;
const OFFLINE_FORBIDDEN = /\bfetch\s*\(|XMLHttpRequest|WebSocket|EventSource|sendBeacon|dangerouslySetInnerHTML|localStorage|sessionStorage|indexedDB|https?:\/\/|\bimport\s*\(|\brequire\s*\(|\beval\s*\(|new Function/;

describe("excluded-vocabulary and offline detectors", () => {
  it("catches plurals, Arabic forms and dynamic imports; ignores legitimate accounting text", () => {
    for (const bad of ["exams", "training courses", "Academy", "quizzes", "student progress", "sandbox", "progress tracking", "أكاديمية", "امتحان", "دورات تدريبية", "الطلاب", "للطالب", "بيئة تجريبية"]) expect(EXCLUDED_TERMS.test(bad), bad).toBe(true);
    for (const good of ["Rent expenses", "Debit and credit", "ordinary course of business", "training room", "claims", "Trial balance", "المطالبات", "قيد مرحَّل", "مصروف الإيجار", "تدريب الموظفين", "اختبار الرصيد"]) expect(EXCLUDED_TERMS.test(good), good).toBe(false);
    expect(OFFLINE_FORBIDDEN.test('const m = await import("./x")')).toBe(true);
    expect(OFFLINE_FORBIDDEN.test('import { a } from "./x";')).toBe(false);
    expect(MARKUP.test("<b>x</b>")).toBe(true);
    expect(MARKUP.test("5 < 6 and debits > credits")).toBe(false);
  });
});

describe("offline and scope guarantees", () => {
  const pageFiles = readdirSync(join(__dirname, "pages")).filter((f) => f.endsWith(".ts"));
  const files = ["index.ts", "registry.ts", "glossary.ts", "types.ts", ...pageFiles.map((f) => `pages/${f}`)];
  const strip = (src: string) => src.replace(/\/\*[\s\S]*?\*\//g, "").replace(/^\s*\/\/.*$/gm, "");
  it("content and loader use no network, dynamic import, HTML injection or storage", () => {
    for (const f of files) expect(strip(readFileSync(join(__dirname, f), "utf8")), f).not.toMatch(OFFLINE_FORBIDDEN);
  });
  it("contains no educational-product vocabulary (permanently excluded by D-285)", () => {
    for (const f of files) expect(strip(readFileSync(join(__dirname, f), "utf8")), f).not.toMatch(EXCLUDED_TERMS);
  });
  it("contains no markup in any content text", () => {
    for (const a of ASSISTANCE) for (const [label, v] of leaves(a)) expect(v, label).not.toMatch(MARKUP);
    for (const g of GLOSSARY) for (const lang of CONTENT_LANGS) { expect(g.term[lang]).not.toMatch(MARKUP); expect(g.definition[lang]).not.toMatch(MARKUP); }
  });
  it("every page file is registered in ASSISTANCE and every entry comes from a page file", () => {
    const registered = ASSISTANCE.map((a) => a.pageId);
    const declared = pageFiles.flatMap((f) => [...readFileSync(join(__dirname, "pages", f), "utf8").matchAll(/^  pageId: "([^"]+)"/gm)].map((m) => m[1]!));
    expect(declared.sort()).toEqual([...registered].sort());
  });
  it("links carry the route's full permission rule (anyScope flag matches the route)", () => {
    for (const p of PAGES) expect(!!p.anyScope, p.id).toBe(routeByPath.get(p.route)?.anyScope === p.permission);
    for (const a of ASSISTANCE) for (const l of resolveLinks(a)) expect(l.anyScope, l.pageId).toBe(PAGES.find((p) => p.id === l.pageId)!.anyScope === true);
  });
});
