import { describe, expect, it } from "vitest";
import { catalog } from "./messages";
import { lwb1Ar, lwb1En } from "./pages/Lw16/kit/catalog";
import { reconAr, reconEn } from "./messages.lwb1.recon";
import { stripTashkeel } from "./qa/brandRules";
import { GLOSSARY } from "./qa/glossary";

/**
 * WP-C2-4 (CLEARANCE-C2 section 10, F7): the new family `lwb1.recon.*` plus the refusal texts that the shipped catalogs lack. The file is registered through kit/catalog.ts (Q-L34), and
 * these tests apply the same rules as the registry-driven QA tests (languageQa, glossary, neutralWording, messagesUnique) to this file directly.
 */
const ph = (s: string): string[] => (s.match(/\{\w+\}/g) ?? ([] as string[])).sort();
const escapeRe = (f: string) => f.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
// The shell catalog now merges this very file (kit/catalog.ts index, Q-L34): "shipped" means everything EXCEPT this file, so the uniqueness rules stay meaningful.
const without = (m: Record<string, string>, own: Record<string, string>) => Object.fromEntries(Object.entries(m).filter(([k]) => !(k in own)));
const shippedAr = without({ ...catalog.ar, ...lwb1Ar }, reconAr);
const shippedEn = without({ ...catalog.en, ...lwb1En }, reconEn);

describe("lwb1.recon catalog (WP-C2-4)", () => {
  it("C2 addendum 1: the three retired keys are gone and the six addendum keys exist with their placeholders (94 keys per language: three removed, six added)", () => {
    for (const k of ["lwb1.recon.session.alreadyOpen", "lwb1.recon.statementLines.partialNotice", "lwb1.recon.col.statementAmountFull"]) { expect(k in reconAr, `ar ${k}`).toBe(false); expect(k in reconEn, `en ${k}`).toBe(false); }
    const added = ["lwb1.recon.session.alreadyOpenLink", "lwb1.recon.session.openExisting", "lwb1.recon.session.alreadyOpenNoLink", "lwb1.recon.import.originalRef", "lwb1.recon.col.statementRemaining", "lwb1.recon.session.close"];
    for (const k of added) { expect(reconAr[k], `ar ${k}`).toBeTruthy(); expect(reconEn[k], `en ${k}`).toBeTruthy(); }
    expect(ph(reconAr["lwb1.recon.import.originalRef"]!)).toEqual(["{id}", "{when}"]);
    expect(Object.keys(reconAr)).toHaveLength(94);
    expect(Object.keys(reconEn)).toHaveLength(94);
  });

  it("has identical Arabic and English keys, non-empty texts and the same placeholders", () => {
    expect(Object.keys(reconAr).sort()).toEqual(Object.keys(reconEn).sort());
    expect(Object.keys(reconAr).length).toBeGreaterThan(80);
    for (const [k, v] of Object.entries(reconAr)) {
      expect(v.trim(), `ar ${k}`).not.toBe("");
      expect(reconEn[k]!.trim(), `en ${k}`).not.toBe("");
      expect(ph(v), `placeholders ${k}`).toEqual(ph(reconEn[k]!));
    }
  });

  it("has no untranslated duplicate of the English text", () => {
    expect(Object.entries(reconAr).filter(([k, v]) => v === reconEn[k]).map(([k]) => k)).toEqual([]);
  });

  it("only uses the family `lwb1.recon.*` and the existing `error.<code>` names", () => {
    for (const k of Object.keys(reconEn)) expect(/^lwb1\.recon\./.test(k) || /^error\.[a-z_]+$/.test(k), k).toBe(true);
  });

  it("defines no key that any shipped catalog (messages.ts and the 17 lwb1 families) already defines (messagesUnique)", () => {
    for (const k of Object.keys(reconAr)) { expect(shippedAr[k], `ar ${k}`).toBeUndefined(); expect(shippedEn[k], `en ${k}`).toBeUndefined(); }
  });

  it("contains no forbidden glossary variant and no third-party name (glossary and neutralWording rules)", () => {
    const hits: string[] = [];
    const ar = Object.entries(reconAr).map(([k, v]) => [k, stripTashkeel(v)] as const);
    const en = Object.entries(reconEn);
    for (const t of GLOSSARY) {
      for (const f of t.forbiddenAr ?? []) for (const [k, v] of ar) if (v.includes(stripTashkeel(f))) hits.push(`${t.id}: ${f} in ${k}`);
      for (const f of t.forbiddenArRegex ?? []) for (const [k, v] of ar) if (new RegExp(f, "u").test(v)) hits.push(`${t.id}: /${f}/ in ${k}`);
      for (const f of t.forbiddenEn ?? []) for (const [k, v] of en) if (new RegExp(`(^|[^A-Za-z.-])${escapeRe(f)}($|[^A-Za-z])`).test(v)) hits.push(`${t.id}: ${f} in ${k}`);
    }
    for (const w of [/excel/i, /microsoft/i, /quickbooks?/i, /\bxero\b/i, /[إا]كسل/, /مايكروسوفت/]) for (const v of [...Object.values(reconAr), ...Object.values(reconEn)]) expect(w.test(v), String(w)).toBe(false);
    for (const v of Object.values(reconAr)) { expect(v).not.toContain("المخازن"); expect(v).not.toContain("الأصناف"); }
    expect(hits).toEqual([]);
  });

  // F7: every refusal code of DS-16 section 7 (matches_not_listed REMOVED, finding L-1) and of section 12 item 5 resolves to a non-empty Arabic and English text.
  const CODES = [
    "reconciliation_not_enabled", "statement_source_store_not_configured", "statement_file_already_imported", "forbidden", "principal_required", "session_not_found", "match_not_found",
    "bank_account_not_found", "session_reviewed", "session_closed", "session_not_open", "session_already_reviewed", "reviewer_not_independent", "reviewer_must_differ", "acknowledger_must_differ",
    "statement_line_not_of_account", "statement_line_over_matched", "ledger_line_over_matched", "ledger_line_not_found", "ledger_line_not_posted", "ledger_line_not_on_bank_account",
    "currency_mismatch", "direction_mismatch", "statement_currency_mismatch", "not_a_bank_account", "match_already_voided", "flag_not_open", "isolation_not_supported",
    "bank_reconciliation_refused", "statement_invalid", "match_invalid", "match_parameters_invalid", "amount_invalid", "note_invalid", "revision_conflict", "precondition_required",
    "invalid_request", "export_too_large", "export_busy", "export_rate_limited", "statement_line_duplicate", "statement_line_in_review", "session_already_open",
  ];
  it("F7: every refusal code resolves to a non-empty AR and EN text in the merged catalogs", () => {
    const ar = { ...shippedAr, ...reconAr };
    const en = { ...shippedEn, ...reconEn };
    const missing = CODES.filter((c) => !(ar[`error.${c}`]?.trim() && en[`error.${c}`]?.trim()));
    expect(missing).toEqual([]);
    expect(CODES.length).toBe(43);
  });

  it("adds `error.<code>` texts only for codes that are missing in the shipped catalogs", () => {
    for (const k of Object.keys(reconEn).filter((x) => x.startsWith("error."))) expect(shippedEn[k], k).toBeUndefined();
    expect(Object.keys(reconEn).filter((x) => x.startsWith("error.")).sort()).toEqual(
      ["error.amount_invalid", "error.currency_mismatch", "error.export_too_large", "error.invalid_request", "error.match_parameters_invalid", "error.note_invalid", "error.precondition_required"],
    );
  });

  it("does not carry the obsolete notice and keeps the live export notice", () => {
    expect(Object.keys(reconEn).some((k) => k.includes("matches_not_listed") || k.includes("matchesNotListed"))).toBe(false);
    expect(reconEn["lwb1.recon.export.matchesNotInExport"]).toBeDefined();
  });

  it("has the Screen A format keys that WP-C2-5 renders", () => {
    for (const k of ["title", "rules", "example", "rule.encoding", "rule.required", "rule.amount", "rule.optional", "rule.refusal"]) expect(reconEn[`lwb1.recon.bankimport.format.${k}`], k).toBeDefined();
  });
});
