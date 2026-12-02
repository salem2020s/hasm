import { readdirSync, readFileSync, statSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";
import { catalog } from "../messages";
import { stripTashkeel } from "./brandRules";
import { GLOSSARY, OPEN_TERMS } from "./glossary";

const arStrings = Object.entries(catalog.ar).map(([k, v]) => [k, stripTashkeel(v)] as const);
const enStrings = Object.entries(catalog.en);
const norm = (s: string) => stripTashkeel(s).trim().toLowerCase();
const escapeRe = (f: string) => f.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");

/** Every forbidden-variant hit of GLOSSARY in the given Arabic (tashkeel-stripped) and English entries; the same function is mutation-tested below. */
function forbiddenHits(ar: readonly (readonly [string, string])[], en: readonly (readonly [string, string])[], skipIds: readonly string[] = []): string[] {
  const hits: string[] = [];
  for (const t of GLOSSARY.filter((x) => !skipIds.includes(x.id))) {
    for (const f of t.forbiddenAr ?? []) for (const [k, v] of ar) if (v.includes(stripTashkeel(f))) hits.push(`${t.id}: forbidden Arabic "${f}" in ${k}`);
    for (const f of t.forbiddenArRegex ?? []) for (const [k, v] of ar) if (new RegExp(f, "u").test(v)) hits.push(`${t.id}: forbidden Arabic pattern /${f}/ in ${k}`);
    for (const f of t.forbiddenEn ?? []) for (const [k, v] of en) if (new RegExp(`(^|[^A-Za-z.-])${escapeRe(f)}($|[^A-Za-z])`).test(v)) hits.push(`${t.id}: forbidden English "${f}" in ${k}`);
  }
  return hits;
}

/** The user-visible text that does not live in the catalogs: the learning (Help) content and the design previews, read as source text (D-338: the scan must not stop at messages*.ts). */
const SRC = join(dirname(fileURLToPath(import.meta.url)), "..");
function sourceFiles(dir: string): string[] {
  return readdirSync(dir).flatMap((n) => { const p = join(dir, n); return statSync(p).isDirectory() ? sourceFiles(p) : /\.(ts|tsx)$/.test(n) && !/\.test\./.test(n) ? [p] : []; });
}
const contentFiles = [...sourceFiles(join(SRC, "learning")), ...sourceFiles(join(SRC, "previews"))];
/** Source text scan: the product-name rule is skipped (code may legitimately contain `hasm` in paths and comments). */
const sourceHits = (files: readonly (readonly [string, string])[]) => forbiddenHits(files.map(([n, t]) => [n, stripTashkeel(t)] as const), files, ["product-name"]);

/** The OWNER-APPROVED terminology (docs/OWNER-DECISIONS-2026-12-02.md section 6), pinned verbatim: id -> [Arabic, English]. */
const OWNER_APPROVED: Record<string, readonly [string, string]> = {
  "product-name": ["حسم", "HASM"], warehouses: ["المستودعات", "Warehouses"], inventory: ["المخزون", "Inventory"], items: ["المواد", "Items"],
  settings: ["الإعدادات", "Settings"], "company-settings": ["إعدادات الشركة", "Company settings"], "company-details-and-settings": ["بيانات وإعدادات الشركة", "Company Details & Settings"],
  "group-account": ["حساب رئيسي", "Group account"], "postable-account": ["حساب فرعي قابل للترحيل", "Postable account"], "flow-mode-policy": ["سياسة سير المستندات", "Flow mode policy"],
  "general-ledger": ["دفتر الأستاذ العام", "General ledger"], "account-statement": ["كشف حساب", "Account statement"], "trial-balance": ["ميزان المراجعة", "Trial balance"],
  "moving-weighted-average": ["المتوسط المرجح المتحرك", "Moving weighted average"], "landed-cost": ["التكلفة الإجمالية للوصول", "Landed cost"], "stock-movement": ["حركة المخزون", "Stock movement"],
  "stock-documents": ["مستندات حركة المخزون", "Stock documents"], "input-tax": ["ضريبة المدخلات", "Input tax"], attachments: ["المرفقات", "Attachments"], "retention-policy": ["سياسة الاحتفاظ", "Retention policy"], "retention-period": ["مدة الاحتفاظ", "Retention period"], "legal-hold": ["تعليق الإتلاف لأسباب قانونية", "Legal hold"], "tax-code": ["رمز الضريبة", "Tax code"], "tax-group": ["مجموعة الضرائب", "Tax group"], "contra-account": ["حساب مقابل", "Contra account"], "output-tax": ["ضريبة المخرجات", "Output tax"],
};

describe("QA glossary (machine-readable data of docs/QA/GLOSSARY.md)", () => {
  it("is not empty and every entry is complete", () => {
    expect(GLOSSARY.length).toBeGreaterThan(20);
    for (const t of GLOSSARY) {
      expect(t.id, "id").toMatch(/^[a-z0-9]+(-[a-z0-9]+)*$/);
      expect(t.ar.trim(), `${t.id} ar`).not.toBe("");
      expect(t.en.trim(), `${t.id} en`).not.toBe("");
      expect(t.source.trim(), `${t.id} source`).not.toBe("");
    }
  });

  it("has no duplicate ids, Arabic terms or English terms", () => {
    const dup = (xs: string[]) => xs.filter((x, i) => xs.indexOf(x) !== i);
    expect(dup(GLOSSARY.map((t) => t.id))).toEqual([]);
    expect(dup(GLOSSARY.map((t) => norm(t.ar)))).toEqual([]);
    expect(dup(GLOSSARY.map((t) => norm(t.en)))).toEqual([]);
  });

  it("every term that names a catalog key equals the shipped Arabic and English wording (nothing invented)", () => {
    const mismatches = GLOSSARY.filter((t) => t.catalogKey).flatMap((t) => {
      const out: string[] = [];
      if (catalog.ar[t.catalogKey!] !== t.ar) out.push(`${t.id}: ar "${t.ar}" != catalog "${catalog.ar[t.catalogKey!]}"`);
      if (catalog.en[t.catalogKey!] !== t.en) out.push(`${t.id}: en "${t.en}" != catalog "${catalog.en[t.catalogKey!]}"`);
      return out;
    });
    expect(mismatches).toEqual([]);
  });

  it("the official name is حسم / HASM", () => {
    const p = GLOSSARY.find((t) => t.id === "product-name")!;
    expect([p.ar, p.en]).toEqual(["حسم", "HASM"]);
  });

  it("no forbidden variant appears in any Arabic or English catalog string", () => {
    expect(forbiddenHits(arStrings, enStrings)).toEqual([]);
  });

  it("no forbidden variant appears in the learning (Help) content or the design previews", () => {
    expect(contentFiles.length).toBeGreaterThan(20);
    expect(sourceHits(contentFiles.map((f) => [f.slice(SRC.length), readFileSync(f, "utf8")] as const))).toEqual([]);
  });

  it("the source scan really detects an old wording planted in a learning page or a preview (mutation check)", () => {
    for (const planted of ['"كشف حساب الأستاذ"', '"حساب رئيسي (مجموعة)"', '"إضافة الأصناف"', '"المتوسط المتحرك"']) expect(sourceHits([["learning/pages/x.ts", `  ar: ${planted},`]]), planted).not.toEqual([]);
    expect(sourceHits([["learning/pages/x.ts", 'en: "the Moving average method"']])).not.toEqual([]);
    expect(sourceHits([["learning/pages/x.ts", 'ar: "كشف حساب وحساب رئيسي وحساب فرعي قابل للترحيل ودفتر الأستاذ العام"']])).toEqual([]);
  });

  it("the forbidden-variant scan really detects every old wording (mutation check of the scan itself)", () => {
    const old = ["تقارير الأستاذ العام", "كشف حساب الأستاذ", "كشف حساب الاستاذ", "سياسة طريقة المسار", "مخازن", "الأصناف", "صنفين", "المتوسط المتحرك", "تكلفة الوصول", "حساب رئيسي (مجموعة)", "حساب تجميعي", "فرعي (قابل للترحيل)", "حساب (قابل للترحيل)", "الأستاذ العام", "في دفتر الأستاذ", "المتوسط المرجّح"];
    for (const o of old) expect(forbiddenHits([["mutant", stripTashkeel(`نص ${o} نص`)]], []), `old wording not detected: ${o}`).not.toEqual([]);
    for (const e of ["Moving average", "moving-average", "Hasm"]) expect(forbiddenHits([], [["mutant", `the ${e} item`]]), e).not.toEqual([]);
    // the approved wordings are NOT flagged
    for (const ok of ["تقارير دفتر الأستاذ العام", "كشف حساب", "سياسة سير المستندات", "المستودعات", "المواد", "المتوسط المرجح المتحرك", "التكلفة الإجمالية للوصول", "حساب رئيسي", "حساب فرعي قابل للترحيل", "دفتر الأستاذ العام"])
      expect(forbiddenHits([["ok", stripTashkeel(ok)]], []), ok).toEqual([]);
  });

  it("the owner-approved terminology is pinned verbatim (OWNER-DECISIONS-2026-12-02.md section 6) and marked approved", () => {
    for (const [id, [ar, en]] of Object.entries(OWNER_APPROVED)) {
      const t = GLOSSARY.find((x) => x.id === id);
      expect(t, id).toBeDefined();
      expect([t!.ar, t!.en], id).toEqual([ar, en]);
      expect(t!.status, id).toBe("approved");
      expect(t!.source, id).toContain("OWNER-DECISIONS-2026-12-02.md");
    }
    expect(GLOSSARY.filter((t) => t.status === "approved").map((t) => t.id).sort()).toEqual(Object.keys(OWNER_APPROVED).sort());
  });

  it("terms that name Arabic catalog keys (English label differs from the approved English name) match exactly", () => {
    const bad = GLOSSARY.flatMap((t) => (t.arCatalogKeys ?? []).filter((k) => catalog.ar[k] !== t.ar).map((k) => `${t.id}: ${k} = "${catalog.ar[k]}" != "${t.ar}"`));
    expect(bad).toEqual([]);
    expect(GLOSSARY.filter((t) => t.arCatalogKeys).length).toBeGreaterThan(2);
  });

  it("the screens carry the approved terms (general ledger page vs account statement tab, flow mode policy, settings)", () => {
    const a = catalog.ar;
    expect([a["nav.gl_reports"], a["rep.title"]]).toEqual(["تقارير دفتر الأستاذ العام", "تقارير دفتر الأستاذ العام"]);   // the page: trial balance + account statement
    expect(a["rep.general_ledger"]).toBe("كشف حساب");                                                                    // the tab: one account's activity
    expect([a["nav.flow_mode"], a["fm.title"]]).toEqual(["سياسة سير المستندات", "سياسة سير المستندات"]);
    expect([a["nav.system_settings"], a["settings.title"], a["nav.details"]]).toEqual(["الإعدادات", "إعدادات الشركة", "بيانات وإعدادات الشركة"]);
    expect(a["inv.valuation.average"]).toBe("المتوسط المرجح المتحرك");
    expect(a["stockbal.method.2"]).toBe(a["inv.valuation.average"]);   // the same valuation method (code 2) is worded identically everywhere
    expect(a["neg.valuation.2"]).toBe(a["inv.valuation.average"]);
    expect(catalog.ar["nav.settings"]).toBeUndefined();               // the unused duplicate was removed (docs/QA/GLOSSARY.md)
    expect(catalog.en["nav.settings"]).toBeUndefined();
  });

  it("a forbidden variant is never itself an approved term or another term's wording", () => {
    const exact = (s: string) => stripTashkeel(s).trim();           // case-sensitive: HASM is approved, Hasm is forbidden
    const approved = new Set(GLOSSARY.flatMap((t) => [exact(t.ar), exact(t.en)]));
    const bad = GLOSSARY.flatMap((t) => [...(t.forbiddenAr ?? []), ...(t.forbiddenEn ?? []), ...(t.proposedForbiddenAr ?? []), ...(t.proposedForbiddenEn ?? [])].filter((f) => approved.has(exact(f))).map((f) => `${t.id}: ${f}`));
    expect(bad).toEqual([]);
  });

  it("the open terms are closed by the owner decisions (D-336 list, D-359): none remain, and the closed ids are approved terms", () => {
    const ids = OPEN_TERMS.map((o) => o.id);
    expect(ids).toEqual([]);
    for (const closed of ["attachments", "retention-policy", "retention-period", "legal-hold", "tax-code", "tax-group", "contra-account"]) expect(GLOSSARY.find((t) => t.id === closed)?.status, closed).toBe("approved");
  });

  it("open terms are unique owner questions and never also approved terms", () => {
    const ids = OPEN_TERMS.map((o) => o.id);
    expect(new Set(ids).size).toBe(ids.length);
    const approvedIds = new Set(GLOSSARY.map((t) => t.id));
    expect(ids.filter((i) => approvedIds.has(i))).toEqual([]);
    for (const o of OPEN_TERMS) expect(o.question.trim(), o.id).not.toBe("");
  });
});
