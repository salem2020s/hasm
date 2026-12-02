import { describe, expect, it } from "vitest";
import { catalog } from "../messages";
import { stripTashkeel } from "./brandRules";
import { GLOSSARY, OPEN_TERMS } from "./glossary";

const arStrings = Object.entries(catalog.ar).map(([k, v]) => [k, stripTashkeel(v)] as const);
const enStrings = Object.entries(catalog.en);
const norm = (s: string) => stripTashkeel(s).trim().toLowerCase();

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
    const hits: string[] = [];
    for (const t of GLOSSARY) {
      for (const f of t.forbiddenAr ?? []) for (const [k, v] of arStrings) if (v.includes(stripTashkeel(f))) hits.push(`${t.id}: forbidden Arabic "${f}" in ${k}`);
      for (const f of t.forbiddenEn ?? []) for (const [k, v] of enStrings) if (new RegExp(`(^|[^A-Za-z.])${f.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")}($|[^A-Za-z])`).test(v)) hits.push(`${t.id}: forbidden English "${f}" in ${k}`);
    }
    expect(hits).toEqual([]);
  });

  it("a forbidden variant is never itself an approved term or another term's wording", () => {
    const exact = (s: string) => stripTashkeel(s).trim();           // case-sensitive: HASM is approved, Hasm is forbidden
    const approved = new Set(GLOSSARY.flatMap((t) => [exact(t.ar), exact(t.en)]));
    const bad = GLOSSARY.flatMap((t) => [...(t.forbiddenAr ?? []), ...(t.forbiddenEn ?? []), ...(t.proposedForbiddenAr ?? []), ...(t.proposedForbiddenEn ?? [])].filter((f) => approved.has(exact(f))).map((f) => `${t.id}: ${f}`));
    expect(bad).toEqual([]);
  });

  it("open terms are unique owner questions and never also approved terms", () => {
    const ids = OPEN_TERMS.map((o) => o.id);
    expect(new Set(ids).size).toBe(ids.length);
    const approvedIds = new Set(GLOSSARY.map((t) => t.id));
    expect(ids.filter((i) => approvedIds.has(i))).toEqual([]);
    for (const o of OPEN_TERMS) expect(o.question.trim(), o.id).not.toBe("");
  });
});
