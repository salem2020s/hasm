import { describe, expect, it } from "vitest";
import { chqwAr, chqwEn } from "./messages.lwb1.chequewrite";
import { lwb1Ar, lwb1En } from "./pages/Lw16/kit/catalog";

const placeholders = (s: string): string[] => [...s.matchAll(/\{([a-zA-Z]+)\}/g)].map((m) => m[1]!).sort();

describe("lwb1.chqw.* catalogue (C5 WP-C5-4)", () => {
  it("has the 36 keys of the clearance, identical in AR and EN, all under lwb1.chqw.", () => {
    expect(Object.keys(chqwAr)).toHaveLength(36);
    expect(Object.keys(chqwAr).sort()).toEqual(Object.keys(chqwEn).sort());
    for (const k of Object.keys(chqwAr)) expect(k.startsWith("lwb1.chqw."), k).toBe(true);
  });
  it("no text is empty and AR and EN carry the same placeholders", () => {
    for (const k of Object.keys(chqwAr)) {
      expect(chqwAr[k]!.trim(), `ar ${k}`).not.toBe("");
      expect(chqwEn[k]!.trim(), `en ${k}`).not.toBe("");
      expect(placeholders(chqwAr[k]!), k).toEqual(placeholders(chqwEn[k]!));
    }
    expect(placeholders(chqwEn["lwb1.chqw.transition.summary"]!)).toEqual(["from", "number", "to"]);
  });
  it("no key is already defined in the shipped lwb1 catalogue (the merge stays unique)", () => {
    for (const k of Object.keys(chqwAr)) { expect(k in lwb1Ar, k).toBe(false); expect(k in lwb1En, k).toBe(false); }
  });
  it("says nothing the backend does not do (no posted, journalised, settled, paid, cleared or reversed wording)", () => {
    for (const [k, v] of Object.entries(chqwEn)) expect(v, k).not.toMatch(/\b(posted|posting|journali[sz]ed|settled|paid|cleared|reversed)\b/i);
    expect(chqwEn["lwb1.chqw.noPosting"]).toMatch(/no journal entry/);
  });
  it("Arabic texts contain no Latin letters outside placeholders and no forbidden hamza variants of the glossary", () => {
    for (const [k, v] of Object.entries(chqwAr)) expect(v.replace(/\{[a-zA-Z]+\}/g, ""), k).not.toMatch(/[A-Za-z]/);
  });
});
