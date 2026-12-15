#!/usr/bin/env node
// Verifier (read-only): proves that 0076_company_supplier_invoice_clearing_register.sql.candidate is a PLAIN RENUMBERING / RENAMING of docs/drafts/company-supplier-invoice-clearing-register-rev6.sql.draft:
// (1) the draft has the approved SHA-256; (2) after mapping every opaque physical name of the candidate back to the draft's readable name (and resolving the draft's [[Entity.Name]] tokens from the committed dictionaries),
// the code of the two files (comments removed, whitespace collapsed) is IDENTICAL and the string literals are identical and contain no opaque name; (3) the candidate defines exactly the expected objects.
// Usage from the repository root: node docs/strategy/mig/final/s6/verify-candidate-equivalence.cjs
const fs = require("fs"), path = require("path"), crypto = require("crypto");
const here = __dirname, root = path.resolve(here, "..", "..", "..", "..", "..", "..");
const dbDir = path.join(root, "src", "backend", "Hasm.Infrastructure", "CompanyDatabase");
const DRAFT_SHA = "861463f4953688e5358b5e5db265bd9f2cee72627ddfeeaaab88780e58472abf";
const draftText = fs.readFileSync(path.join(root, "docs", "drafts", "company-supplier-invoice-clearing-register-rev6.sql.draft"), "utf8");
const cand = fs.readFileSync(path.join(here, "0076_company_supplier_invoice_clearing_register.sql.candidate"), "utf8");
const fail = (m) => { console.error("FAIL: " + m); process.exit(1); };
const sha = (s) => crypto.createHash("sha256").update(s).digest("hex");
if (sha(draftText) !== DRAFT_SHA) fail("the draft hash differs from the approved one: " + sha(draftText));
const E = "SupplierInvoiceClearing", SEED = "hasm.company.supplier-invoice-clearing.v1:";
const prefixOf = (t) => { const l = t.split(".").pop(); if (!t.includes(".")) return "t_"; if (/^Fn[A-Z]/.test(l)) return "f_"; if (/^Tr[A-Z]/.test(l)) return "r_"; if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(l)) return "k_"; return "c_"; };
const phys = (t) => prefixOf(t) + sha(SEED + t).slice(0, 8);
// readable name -> logical token (independent restatement of the mapping)
const R = { "": E, clearing_document_id: "ClearingDocumentId", kind: "Kind", clearing_line_no: "ClearingLineNo", receipt_document_id: "ReceiptDocumentId", receipt_line_no: "ReceiptLineNo", quantity: "Quantity", grni_debit: "GrniDebit", tax_debit: "TaxDebit", tax_id: "TaxId", is_final_residual: "IsFinalResidual", minor_units: "MinorUnits", journal_entry_id: "JournalEntryId", grni_account_id: "GrniAccountId", tx_id: "TxId", content_hash: "ContentHash",
  _pk: "Pk", _uq_receipt_line: "UqReceiptLine", _fk_invoice_line: "FkInvoiceLine", _fk_receipt_valuation: "FkReceiptValuation", _fk_journal: "FkJournal", _fk_grni_account: "FkGrniAccount", _ck_values: "CkValues", _ix_receipt_line: "IxReceiptLine", _ix_journal: "IxJournal",
  _hash: "FnHash", _share: "FnShare", _guard: "FnGuard", _append_only: "FnAppendOnly", _check_row_data: "FnCheckRowData", _check_journal: "FnCheckJournal", _check_row: "FnCheckRow", _check_document: "FnCheckDocument", _check_link: "FnCheckLink", _check: "FnCheck", _journal_guard: "FnJournalGuard", _return_link_guard: "FnReturnLinkGuard",
  _tr_guard: "TrGuard", _tr_no_change: "TrNoChange", _tr_no_truncate: "TrNoTruncate", _ctr_row: "TrDeferredRow", _ctr_document: "TrDeferredDocument", _ctr_link: "TrDeferredLink", _tr_journal: "TrJournal", _tr_return_link: "TrReturnLink" };
const back = new Map();   // physical -> readable
for (const [rd, tk] of Object.entries(R)) {
  const readable = rd.startsWith("_") ? "supplier_invoice_clearing" + rd : (rd === "" ? "supplier_invoice_clearing" : rd);
  const p = rd === "" ? phys(E) : phys(E + "." + tk);
  if (back.has(p)) fail("physical collision " + p);
  back.set(p, readable);
}
function parseDictionary(file) { const text = fs.readFileSync(path.join(dbDir, file), "utf8"), map = new Map(); for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g)) for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]); return map; }
const EXISTING = new Map(); for (const f of fs.readdirSync(dbDir).filter((n) => /^CompanySchema.*\.cs$/.test(n) && n !== "CompanySchema.SupplierInvoiceClearing.cs")) for (const [k, v] of parseDictionary(f)) EXISTING.set(k, v);
const draftResolved = draftText.replace(/\[\[([A-Za-z0-9.]+)\]\]/g, (_, k) => { const v = EXISTING.get(k); if (!v) fail("unknown existing name " + k); return v; });
// segment into code / string literals / comments
function split(s) { const code = [], strs = []; let i = 0, cur = ""; while (i < s.length) { if (s.startsWith("--", i)) { const j = s.indexOf("\n", i); i = j < 0 ? s.length : j; continue; } if (s[i] === "'") { let j = i + 1; for (;;) { if (s[j] === "'" && s[j + 1] === "'") j += 2; else if (s[j] === "'") { j++; break; } else j++; } strs.push(s.slice(i, j)); cur += "'S'"; i = j; continue; } cur += s[i++]; } code.push(cur); return { code: code.join("").replace(/\s+/g, " ").trim(), strs }; }
const a = split(draftResolved), b = split(cand);
for (const s of b.strs) if (/\b[tcfkr]_[0-9a-f]{8}\b/.test(s)) fail("a string literal of the candidate contains an opaque name: " + s);
const used = new Set();
b.code = b.code.replace(/\b[tcfkr]_[0-9a-f]{8}\b/g, (m) => { if (back.has(m)) { used.add(m); return back.get(m); } return m; });
if (used.size !== back.size) fail(`only ${used.size} of ${back.size} new names occur in the candidate`);
if (JSON.stringify(a.strs) !== JSON.stringify(b.strs)) fail("the string literals differ");
if (a.code !== b.code) { let i = 0; while (a.code[i] === b.code[i]) i++; fail("the code differs near: draft [" + a.code.slice(Math.max(0, i - 60), i + 80) + "] candidate [" + b.code.slice(Math.max(0, i - 60), i + 80) + "]"); }
const codeOnly = cand.split("\n").map((l) => l.replace(/^\s*--.*$/, "")).join("\n");   // comment lines removed (no comment sits after code on a line of this file; checked by the equivalence above)
const count = (re) => (codeOnly.match(re) || []).length;
const facts = { createTable: count(/^CREATE TABLE /gm), createIndex: count(/^CREATE INDEX /gm), createFunction: count(/^CREATE FUNCTION /gm), createTrigger: count(/^CREATE TRIGGER /gm), createConstraintTrigger: count(/^CREATE CONSTRAINT TRIGGER /gm), doBlocks: count(/^DO \$\$/gm),
  forbidden: count(/\b(DROP|GRANT|REVOKE|SECURITY DEFINER|SET search_path|ALTER TABLE|CREATE EXTENSION|INSERT INTO|DELETE FROM|UPDATE\s+\S+\s+SET)\b/g) };
console.log(JSON.stringify({ result: "EQUIVALENT", draftSha256: sha(draftText), candidateSha256: sha(cand), newNames: back.size, string_literals: a.strs.length, ...facts }));
if (facts.createTable !== 1 || facts.createFunction !== 12 || facts.createTrigger !== 5 || facts.createConstraintTrigger !== 3 || facts.createIndex !== 2 || facts.doBlocks !== 1 || facts.forbidden !== 0) fail("unexpected object counts " + JSON.stringify(facts));
