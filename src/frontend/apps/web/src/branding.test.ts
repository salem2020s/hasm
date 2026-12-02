import { describe, expect, it } from "vitest";
import indexHtml from "../index.html?raw";
import { AR_BRAND, AR_FORBIDDEN, EN_BRAND, EN_FORBIDDEN, stripTashkeel } from "./qa/brandRules";

const modules = import.meta.glob<Record<string, unknown>>(["./messages.*.ts", "!./messages.test.ts"], { eager: true });

function entries(lang: "Ar" | "En"): [string, string][] {
  const out: [string, string][] = [];
  for (const [file, mod] of Object.entries(modules))
    for (const [name, value] of Object.entries(mod)) {
      if (!name.endsWith(lang) || typeof value !== "object" || value === null) continue;
      for (const [key, text] of Object.entries(value)) if (typeof text === "string") out.push([`${file}:${key}`, text]);
    }
  return out;
}

describe("branding and known-mistake rules (language QA)", () => {
  const ar = entries("Ar");
  const en = entries("En");

  it("discovers the catalogs (guards against a glob that matches nothing)", () => {
    expect(ar.length).toBeGreaterThan(500);
    expect(en.length).toBeGreaterThan(500);
  });

  it("the official name is حسم in Arabic and HASM in English", () => {
    expect(ar.find(([k]) => k.endsWith(":appName"))?.[1]).toBe(AR_BRAND);
    expect(en.find(([k]) => k.endsWith(":appName"))?.[1]).toBe(EN_BRAND);
  });

  it("no Arabic string misspells the product name", () => {
    const hits = ar.flatMap(([k, t]) => AR_FORBIDDEN.filter((r) => r.pattern.test(stripTashkeel(t))).map((r) => `${k}: ${r.why}`));
    expect(hits).toEqual([]);
  });

  it("no English string writes the product name in another casing", () => {
    const hits = en.flatMap(([k, t]) => EN_FORBIDDEN.filter((r) => r.pattern.test(t)).map((r) => `${k}: ${r.why}`));
    expect(hits).toEqual([]);
  });

  it("the rules themselves catch the known mistakes (the check is not vacuous)", () => {
    for (const bad of ["هسم", "كيف تعمل في هاسم", "مرحباً بك في هَسم"]) expect(AR_FORBIDDEN.some((r) => r.pattern.test(stripTashkeel(bad)))).toBe(true);
    for (const ok of ["حسم", "مرحباً بك في حسم", "حسم الخصم من الفاتورة"]) expect(AR_FORBIDDEN.some((r) => r.pattern.test(stripTashkeel(ok)))).toBe(false);
    expect(EN_FORBIDDEN.some((r) => r.pattern.test("Welcome to Hasm"))).toBe(true);
    expect(EN_FORBIDDEN.some((r) => r.pattern.test("Welcome to HASM"))).toBe(false);
  });

  it("index.html carries the exact bilingual title", () => {
    expect(indexHtml).toContain(`<title>${EN_BRAND} — ${AR_BRAND}</title>`);
  });
});
