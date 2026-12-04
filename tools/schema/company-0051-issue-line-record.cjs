#!/usr/bin/env node
// Deterministic generator for the company migration of the per-issued-line record of the commercial issue (Phase 3.13 S4d3-5e, plan docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md section "S4d3-5e", owner decisions
// D-336, D-354 and D-363; number 0051, allocated by merge order; to renumber, change MIGRATION below and rename the committed SQL file; the name seed does NOT contain the number).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{IssueLineRecord.FnGuard}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.issue-line-record.v1:" + token)
// (same rules as tools/schema/company-0049-commercial-accounting.cjs and company-0050-commercial-issue-counter.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist are
// written [[Entity.Name]] and resolved from the committed generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0051-issue-line-record.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0051";   // company migration number (merge order); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_issue_line_record.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.IssueLineRecord.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map(["CompanySchema.Accounts.cs", "CompanySchema.InventoryAccounting.cs", "CompanySchema.CommercialIssueCounter.cs", "CompanySchema.CommercialAccounting.cs", "CompanySchema.PhysicalEvent.cs", "CompanySchema.StockDocuments.cs",
  "CompanySchema.StockPosting.cs", "CompanySchema.LedgerJournal.cs"].flatMap((f) => [...parseDictionary(f)]));
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE (outside the SQL template, the generated SQL is unchanged by it): like the 0044, 0045, 0049 and 0050 functions, the trigger functions are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe
// only because the runtime role holds no CREATE and no TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise). They use no dynamic SQL and take no explicit lock (the only locks are those of the foreign keys of the inserted row).
const TEMPLATE = `-- Migration ${MIGRATION}: the per-issued-line record of the commercial issue (Phase 3.13 S4d3-5e, plan docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md section S4d3-5e, owner decisions D-336, D-354 and D-363).
-- Forward-only and ADDITIVE: ONE new append-only table with its structural guard, ONE DEFERRED consistency check that judges only a row of the new feature, and ONE DEFERRED completeness check on the commercial physical event line table.
-- No existing function, trigger, constraint, table or row is replaced, dropped, read for change or modified; nothing is seeded and no existing issue is backfilled (a line WITHOUT a record is a line issued before this migration and is read as
-- issued on the company counter K, see the plan). NOTHING is added to the stock posting table and there is no marker table.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0051-issue-line-record.cjs (logical dictionary: CompanySchema.IssueLineRecord.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: one row per ISSUED commercial line (an outbound physical event line: a delivery line, or a direct-mode invoice line) that records WHERE the cost of the issue went: the stock document and its posting line, the issue journal (null for a
-- zero-cost issue, which books nothing), the cost holder account H (the company issue counter K, or the separate commercial counter KC), whether a reclassification of the cost is required later (reclass_required), the commercial accounting
-- mapping version used (only when a reclassification is required), the issued cost, the executed quantity, the recording time and the transaction id (used only to prove that the row was written in the transaction of its physical event).
-- The record is a FACT about an issue: it posts nothing, moves nothing and changes no journal. With the clearing disabled (production) every row names K and reclass_required false.
--
-- STRUCTURAL GUARDS of every row (BEFORE INSERT, one new function; the same function refuses UPDATE, DELETE and TRUNCATE):
--   * append-only: a row is never changed or removed by anybody;
--   * SAME TRANSACTION: a row is insertable only in the transaction that wrote the physical event row of its issued line (xmin of the event row equals the current transaction id, the precedent of 0022 and 0049; inside a savepoint
--     the xmin is a subtransaction id, so such a write is refused, fail closed) and its transaction id column equals the current transaction id;
--   * the event is an OUTBOUND event (kind 1) of the stock document named by the row, the row names an existing posting line of that document's stock posting, its journal is the journal of that posting, and its executed quantity is
--     the quantity of the event line; a row with a journal names a holder and a row without a journal names none, costs 0 and requires no reclassification (CHECK);
--   * reclass_required is false only when H is the company issue counter K of the accounting version the posting used; when it is true H is K or the commercial counter KC of that version, and the mapping version is named (CHECK, both ways).
-- CONSISTENCY at COMMIT (DEFERRED, ONLY for a row whose reclass_required is true, the new feature): its cost equals the amount of its stock posting line, and the cost of all rows of the stock document equals the debit of its journal on H
-- with no debit on any other account. For a row with reclass_required false the same facts are REPORTED by the derived checks of the later slices and never abort anything.
-- COMPLETENESS at COMMIT (DEFERRED, on the physical event line table): an event line of kind 1 (outbound ONLY; no inbound event is ever judged) whose stock document HAS a stock posting must have its record. An older build that approves a
-- commercial outbound document after this migration therefore fails closed at COMMIT, nothing persists and the approval can be retried, so NO post-migration issued line lacks a record. Fixtures that insert outbound events for stock documents
-- without a posting are not judged.

CREATE TABLE {{IssueLineRecord}} (
    {{IssueLineRecord.EventId}} uuid NOT NULL,
    {{IssueLineRecord.EventLineNo}} integer NOT NULL,
    {{IssueLineRecord.StockDocumentId}} uuid NOT NULL,
    {{IssueLineRecord.PostingLineNo}} integer NOT NULL,
    {{IssueLineRecord.JournalEntryId}} uuid NULL,
    {{IssueLineRecord.HolderAccountId}} uuid NULL,
    {{IssueLineRecord.ReclassRequired}} boolean NOT NULL,
    {{IssueLineRecord.MappingVersionId}} uuid NULL,
    {{IssueLineRecord.IssuedCost}} numeric(28,6) NOT NULL,
    {{IssueLineRecord.ExecutedQuantity}} numeric(28,10) NOT NULL,
    {{IssueLineRecord.RecordedAtUtc}} timestamptz NOT NULL,
    {{IssueLineRecord.TxId}} bigint NOT NULL DEFAULT txid_current(),
    CONSTRAINT {{IssueLineRecord.Pk}} PRIMARY KEY ({{IssueLineRecord.EventId}}, {{IssueLineRecord.EventLineNo}}),
    CONSTRAINT {{IssueLineRecord.UqPostingLine}} UNIQUE ({{IssueLineRecord.StockDocumentId}}, {{IssueLineRecord.PostingLineNo}}),
    CONSTRAINT {{IssueLineRecord.FkEventLine}} FOREIGN KEY ({{IssueLineRecord.EventId}}, {{IssueLineRecord.EventLineNo}}) REFERENCES [[DocumentPhysicalEventLine.Table]] ([[DocumentPhysicalEventLine.EventId]], [[DocumentPhysicalEventLine.LineNo]]),
    CONSTRAINT {{IssueLineRecord.FkStockDocument}} FOREIGN KEY ({{IssueLineRecord.StockDocumentId}}) REFERENCES [[StockDocument.Table]] ([[StockDocument.Id]]),
    CONSTRAINT {{IssueLineRecord.FkJournal}} FOREIGN KEY ({{IssueLineRecord.JournalEntryId}}) REFERENCES [[JournalEntry.Table]] ([[JournalEntry.Id]]),
    CONSTRAINT {{IssueLineRecord.FkHolder}} FOREIGN KEY ({{IssueLineRecord.HolderAccountId}}) REFERENCES [[Account.Table]] ([[Account.Id]]),
    CONSTRAINT {{IssueLineRecord.FkMappingVersion}} FOREIGN KEY ({{IssueLineRecord.MappingVersionId}}) REFERENCES [[CommercialAccountingVersion.Table]] ([[CommercialAccountingVersion.Id]]),
    CONSTRAINT {{IssueLineRecord.CkValues}} CHECK (
        {{IssueLineRecord.EventLineNo}} BETWEEN 1 AND 10000 AND {{IssueLineRecord.PostingLineNo}} >= 1
        AND {{IssueLineRecord.IssuedCost}} >= 0 AND {{IssueLineRecord.ExecutedQuantity}} > 0
        AND (({{IssueLineRecord.JournalEntryId}} IS NULL) = ({{IssueLineRecord.HolderAccountId}} IS NULL))
        AND ({{IssueLineRecord.JournalEntryId}} IS NOT NULL OR ({{IssueLineRecord.IssuedCost}} = 0 AND NOT {{IssueLineRecord.ReclassRequired}}))
        AND ({{IssueLineRecord.ReclassRequired}} = ({{IssueLineRecord.MappingVersionId}} IS NOT NULL))
    )
);
CREATE INDEX {{IssueLineRecord.IxJournal}} ON {{IssueLineRecord}} ({{IssueLineRecord.JournalEntryId}});

CREATE FUNCTION {{IssueLineRecord.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    ekind smallint; esd uuid; equantity numeric;
    pid uuid; pjournal uuid; pversion uuid;
    k uuid; kc uuid;
BEGIN
    IF TG_LEVEL = 'STATEMENT' OR TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'issue line records are append-only'; END IF;
    IF NEW.{{IssueLineRecord.TxId}} <> txid_current() THEN RAISE EXCEPTION 'an issue line record carries the id of the transaction that writes it'; END IF;
    SELECT e.[[DocumentPhysicalEvent.Kind]], e.[[DocumentPhysicalEvent.StockDocumentId]] INTO ekind, esd
      FROM [[DocumentPhysicalEvent.Table]] e
     WHERE e.[[DocumentPhysicalEvent.Id]] = NEW.{{IssueLineRecord.EventId}} AND e.xmin::text = (txid_current() & 4294967295)::text;
    IF NOT FOUND THEN RAISE EXCEPTION 'an issue line record is written only in the transaction that wrote its physical event'; END IF;
    IF ekind IS DISTINCT FROM 1 OR esd IS DISTINCT FROM NEW.{{IssueLineRecord.StockDocumentId}} THEN RAISE EXCEPTION 'an issue line record belongs to an outbound event of its stock document'; END IF;
    SELECT l.[[DocumentPhysicalEventLine.Quantity]] INTO equantity FROM [[DocumentPhysicalEventLine.Table]] l
     WHERE l.[[DocumentPhysicalEventLine.EventId]] = NEW.{{IssueLineRecord.EventId}} AND l.[[DocumentPhysicalEventLine.LineNo]] = NEW.{{IssueLineRecord.EventLineNo}};
    IF equantity IS DISTINCT FROM NEW.{{IssueLineRecord.ExecutedQuantity}} THEN RAISE EXCEPTION 'the executed quantity of an issue line record is the quantity of its event line'; END IF;
    SELECT p.[[StockPosting.Id]], p.[[StockPosting.JournalEntryId]], p.[[StockPosting.AccountingVersionId]] INTO pid, pjournal, pversion
      FROM [[StockPosting.Table]] p WHERE p.[[StockPosting.DocumentId]] = NEW.{{IssueLineRecord.StockDocumentId}};
    IF NOT FOUND THEN RAISE EXCEPTION 'an issue line record names a document that has a stock posting'; END IF;
    IF NOT EXISTS (SELECT 1 FROM [[StockPostingLine.Table]] x WHERE x.[[StockPostingLine.PostingId]] = pid AND x.[[StockPostingLine.LineNo]] = NEW.{{IssueLineRecord.PostingLineNo}}) THEN
        RAISE EXCEPTION 'an issue line record names a line of the stock posting';
    END IF;
    IF NEW.{{IssueLineRecord.JournalEntryId}} IS DISTINCT FROM pjournal THEN RAISE EXCEPTION 'the journal of an issue line record is the journal of its stock posting'; END IF;
    IF NEW.{{IssueLineRecord.HolderAccountId}} IS NOT NULL THEN
        SELECT v.[[InventoryAccountingVersion.IssueCounterAccountId]], v.[[CommercialIssueCounter.AccountId]] INTO k, kc
          FROM [[InventoryAccountingVersion.Table]] v WHERE v.[[InventoryAccountingVersion.Id]] = pversion;
        IF NEW.{{IssueLineRecord.HolderAccountId}} IS DISTINCT FROM k
           AND NOT (NEW.{{IssueLineRecord.ReclassRequired}} AND kc IS NOT NULL AND NEW.{{IssueLineRecord.HolderAccountId}} = kc) THEN
            RAISE EXCEPTION 'the cost holder is the company issue counter, or the commercial issue counter when a reclassification is required';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{IssueLineRecord.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{IssueLineRecord}} FOR EACH ROW EXECUTE FUNCTION {{IssueLineRecord.FnGuard}}();
CREATE TRIGGER {{IssueLineRecord.TrTruncate}} BEFORE TRUNCATE ON {{IssueLineRecord}} FOR EACH STATEMENT EXECUTE FUNCTION {{IssueLineRecord.FnGuard}}();
REVOKE ALL ON TABLE {{IssueLineRecord}} FROM PUBLIC;

-- CONSISTENCY at COMMIT, only for a row of the new feature (reclass_required true; the WHEN clause means no other row ever runs it)
CREATE FUNCTION {{IssueLineRecord.FnConsistency}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    pid uuid; amount numeric; recorded numeric; debit_holder numeric; debit_other numeric;
BEGIN
    SELECT p.[[StockPosting.Id]] INTO pid FROM [[StockPosting.Table]] p WHERE p.[[StockPosting.DocumentId]] = NEW.{{IssueLineRecord.StockDocumentId}};
    SELECT x.[[StockPostingLine.Amount]] INTO amount FROM [[StockPostingLine.Table]] x WHERE x.[[StockPostingLine.PostingId]] = pid AND x.[[StockPostingLine.LineNo]] = NEW.{{IssueLineRecord.PostingLineNo}};
    IF amount IS DISTINCT FROM NEW.{{IssueLineRecord.IssuedCost}} THEN RAISE EXCEPTION 'the cost of a reclass-required issue line record equals the amount of its stock posting line'; END IF;
    SELECT COALESCE(sum(r.{{IssueLineRecord.IssuedCost}}), 0) INTO recorded FROM {{IssueLineRecord}} r WHERE r.{{IssueLineRecord.StockDocumentId}} = NEW.{{IssueLineRecord.StockDocumentId}};
    SELECT COALESCE(sum(j.[[JournalLine.BaseDebit]]) FILTER (WHERE j.[[JournalLine.Account]] = NEW.{{IssueLineRecord.HolderAccountId}}), 0),
           COALESCE(sum(j.[[JournalLine.BaseDebit]]) FILTER (WHERE j.[[JournalLine.Account]] <> NEW.{{IssueLineRecord.HolderAccountId}}), 0) INTO debit_holder, debit_other
      FROM [[JournalLine.Table]] j WHERE j.[[JournalLine.Entry]] = NEW.{{IssueLineRecord.JournalEntryId}};
    IF debit_other <> 0 OR debit_holder <> recorded THEN
        RAISE EXCEPTION 'the cost recorded for a reclass-required issue equals the debit of its journal on the cost holder';
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{IssueLineRecord.TrConsistency}} AFTER INSERT ON {{IssueLineRecord}} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
    WHEN (NEW.{{IssueLineRecord.ReclassRequired}}) EXECUTE FUNCTION {{IssueLineRecord.FnConsistency}}();

-- COMPLETENESS at COMMIT on the physical event line table: an OUTBOUND (kind 1) event line whose stock document has a stock posting must have its issue line record
CREATE FUNCTION {{IssueLineRecord.FnComplete}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    ekind smallint; esd uuid;
BEGIN
    SELECT e.[[DocumentPhysicalEvent.Kind]], e.[[DocumentPhysicalEvent.StockDocumentId]] INTO ekind, esd FROM [[DocumentPhysicalEvent.Table]] e WHERE e.[[DocumentPhysicalEvent.Id]] = NEW.[[DocumentPhysicalEventLine.EventId]];
    IF ekind = 1
       AND EXISTS (SELECT 1 FROM [[StockPosting.Table]] p WHERE p.[[StockPosting.DocumentId]] = esd)
       AND NOT EXISTS (SELECT 1 FROM {{IssueLineRecord}} r WHERE r.{{IssueLineRecord.EventId}} = NEW.[[DocumentPhysicalEventLine.EventId]] AND r.{{IssueLineRecord.EventLineNo}} = NEW.[[DocumentPhysicalEventLine.LineNo]]) THEN
        RAISE EXCEPTION 'an issued outbound event line has its issue line record';
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{IssueLineRecord.TrComplete}} AFTER INSERT ON [[DocumentPhysicalEventLine.Table]] DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{IssueLineRecord.FnComplete}}();
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.issue-line-record.v1:" + token).digest("hex").slice(0, 8);

function existingNames() {
  const names = new Set();
  const scan = (dir) => {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
      const p = path.join(dir, e.name);
      if (e.isDirectory()) { if (e.name !== "bin" && e.name !== "obj") scan(p); continue; }
      if (p === outSql || p === outCs) continue;
      if (/\d{4}_company_accounting_event_record\.sql$/.test(p)) continue;   // a later migration (0052, S4d3-5g): it REFERENCES the names of this one
      if (/\d{4}_company_revenue_recognition_record\.sql$/.test(p)) continue;   // a later migration (0053, S4d-6c): it REFERENCES the names of this one
      if (!/\.(sql|cs)$/.test(e.name)) continue;
      for (const m of fs.readFileSync(p, "utf8").matchAll(/\b[tcfkr]_[0-9a-f]{8}\b/g)) names.add(m[0]);
    }
  };
  scan(path.join(infra, "CompanyDatabase")); scan(path.join(infra, "SystemDatabase"));
  return names;
}

function generate() {
  const body = TEMPLATE.replace(/\[\[([A-Za-z0-9.]+)\]\]/g, (_, k) => ext(k));
  const tokens = [...new Set([...body.matchAll(/\{\{([A-Za-z0-9.]+)\}\}/g)].map((m) => m[1]))];
  const taken = existingNames();
  const byToken = new Map(), seen = new Map();
  for (const t of tokens) {
    const name = physical(t);
    if (taken.has(name)) throw new Error(`collision with an existing name: ${t} -> ${name}`);
    if (seen.has(name)) throw new Error(`collision inside the migration: ${t} and ${seen.get(name)} -> ${name}`);
    seen.set(name, t); byToken.set(t, name);
  }
  const sql = body.replace(/\{\{([A-Za-z0-9.]+)\}\}/g, (_, t) => byToken.get(t));
  const entities = [...new Set(tokens.map((t) => t.split(".")[0]))];
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0051-issue-line-record.cjs for the company migration of the per-issued-line record of the commercial issue (S4d3-5e, D-336, D-354). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// The entity names the new table together with its columns, constraints, index, functions and triggers (the completeness function and trigger are attached to the physical event line table).\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> IssueLineRecordMap { get; } = new Dictionary<string, string>\n    {\n";
  for (const t of tokens) cs += `        ["${t}"] = ${t.includes(".") ? t : t + ".Table"},\n`;
  cs += "    };\n}\n";
  return { sql, cs };
}

const { sql, cs } = generate();
const mode = process.argv[2];
if (mode === "--write") { fs.writeFileSync(outSql, sql); fs.writeFileSync(outCs, cs); console.log("written"); }
else if (mode === "--check") {
  const norm = (s) => s.replace(/\r\n/g, "\n");
  const ok = fs.existsSync(outSql) && fs.existsSync(outCs) && norm(fs.readFileSync(outSql, "utf8")) === sql && norm(fs.readFileSync(outCs, "utf8")) === cs;
  if (!ok) { console.error("generated issue-line-record schema differs from the committed files"); process.exit(1); }
  console.log("issue-line-record schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
