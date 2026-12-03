#!/usr/bin/env node
// Deterministic generator for the company migration of the accounting event record of the commercial cost of goods sold reclassification (Phase 3.13 S4d3-5g, plan docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md section "S4d3-5g",
// owner decisions D-336, D-354 and D-372; number 0052, allocated by merge order; to renumber, change MIGRATION below and rename the committed SQL file; the name seed does NOT contain the number).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{AccountingEventRecord.FnGuard}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.accounting-event-record.v1:" + token)
// (same rules as tools/schema/company-0051-issue-line-record.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist are written [[Entity.Name]] and resolved from the committed
// generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0052-accounting-event-record.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0052";   // company migration number (merge order); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_accounting_event_record.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.AccountingEventRecord.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map(["CompanySchema.Accounts.cs", "CompanySchema.CommercialAccounting.cs", "CompanySchema.Commercial.cs", "CompanySchema.DocumentLink.cs", "CompanySchema.ExecutionIntegrity.cs", "CompanySchema.IssueLineRecord.cs",
  "CompanySchema.PhysicalEvent.cs", "CompanySchema.StockPosting.cs", "CompanySchema.LedgerJournal.cs"].flatMap((f) => [...parseDictionary(f)]));
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE (outside the SQL template, the generated SQL is unchanged by it): like the 0044, 0045, 0049, 0050 and 0051 functions, the trigger functions are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are
// safe only because the runtime role holds no CREATE and no TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise). They use no dynamic SQL. The only explicit locks are the ones the plan names: the attempt guard locks
// the document row FOR UPDATE before it reads the maximum attempt, and the late-link function takes the 0030 / 0045 lock order (documents FOR SHARE in id order, then lines FOR NO KEY UPDATE in id order).
const TEMPLATE = `-- Migration ${MIGRATION}: the accounting event record of the commercial cost of goods sold reclassification and the late-link guard (Phase 3.13 S4d3-5g, plan docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md section S4d3-5g, owner decisions D-336, D-354 and D-372).
-- Forward-only and ADDITIVE: TWO new append-only tables with their structural guards, ONE DEFERRED completeness-and-amount check on both, and ONE new BEFORE INSERT trigger on the document link table (the late-link guard).
-- No existing function, trigger, constraint, table or row is replaced, dropped, read for change or modified; nothing is seeded and nothing is backfilled. Nothing writes to these tables yet (production behaviour is unchanged).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0052-accounting-event-record.cjs (logical dictionary: CompanySchema.AccountingEventRecord.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (1): the ACCOUNTING EVENT RECORD, DESIGNED FOR RE-CREATION (decision OQ-7 of D-336: a cancelled reclassification journal frees its key and a permissioned operation re-creates it). A HEADER row per ATTEMPT: the document that carries the
-- event, the event kind (1 = cost of goods sold), the event key (commdoc:<document>:accounting:cogs), the attempt number, the commercial accounting mapping version used, the account K the cost is reclassified from and the account C it is
-- reclassified to, the reclassification journal, the recording time and the transaction id (used only to prove same-transaction writes). UNIQUE per (document, event kind, attempt); attempts are CONTIGUOUS from 1. Attribution LINES (the issued
-- delivery or invoice line, the invoice or return link when there is one, the quantity, the K amount, the other amount and the final flag) belong to exactly one attempt. The record is a FACT about a reclassification: it posts nothing and moves nothing.
-- STRUCTURAL GUARDS of every header (BEFORE INSERT, one new function; the same function refuses UPDATE, DELETE and TRUNCATE):
--   * append-only: a row is never changed or removed by anybody (the cancelled attempt stays as history);
--   * the ATTEMPT GUARD takes its lock FIRST (the document row FOR UPDATE, before the maximum attempt is read) and is judged at READ COMMITTED only (a snapshot older than the lock could miss a concurrent attempt): attempt n+1 is allowed only
--     when the journal of attempt n is CANCELLED (a Reversed journal keeps its key and allows no new attempt), so exactly one LIVE record (journal not cancelled) exists per (document, event kind); a concurrent second attempt waits for the lock and
--     then finds the new maximum, so attempts stay contiguous;
--   * the journal exists, carries the event key and is not itself cancelled or reversed;
--   * M-6: every issued (outbound, kind 1, with a stock posting) event line of the document has its issue line record of migration 0051, so a reclassification with no issue line record (a writer defect) cannot exist.
-- STRUCTURAL GUARDS of every attribution line (BEFORE INSERT, one new function; the same function refuses UPDATE, DELETE and TRUNCATE): append-only; written ONLY in the transaction that wrote its header (xmin of the header row equals the current
-- transaction id, the precedent of 0022, 0049 and 0051: a later transaction cannot add a line to a decided record); the issued line is an outbound (kind 1) event line, of the document of the record when there is no link; a link, when named, is an
-- invoice or return link (kind 2 or 3) INTO the document of the record that leaves the document line of the issued event line.
-- CHECK AT COMMIT (DEFERRED, on the header and on every line, one new function): the record has attribution lines; its journal carries the event key; the journal is balanced; and the attribution amounts (K amount plus other amount, all lines of the
-- attempt) equal the debit total of ITS journal. Checking after the last line means SET CONSTRAINTS ALL IMMEDIATE can only move the check, never skip it.
--
-- WHAT THIS IS (2): the LATE-LINK GUARD, the ONLY new trigger on a legacy table (the document link table). A NEW function and a NEW BEFORE INSERT trigger; the 0030 and 0045 functions are not replaced and their triggers are not touched. For an
-- Invoices (kind 2) link ONLY (kinds 1, 3 and 4 are never judged, and take no lock here) it refuses the link when (clause 1) the invoice document has a LIVE accounting event record (a record whose journal is not cancelled), or (clause 2) the
-- invoice has a journal under commdoc:<id>:accounting:revenue that is not cancelled AND its stored flow mode is separate (shape 2). Both clauses read STORED facts only and never derive the carrier rule in SQL. Same lock order as 0030 and 0045
-- (the two documents FOR SHARE in id order, then the two lines FOR NO KEY UPDATE in id order, BEFORE anything is read), read-only afterwards, so the result does not depend on the firing order of the BEFORE INSERT triggers of the table (0030, 0039, 0045 and this one).
-- No isolation rule is repeated here: the 0039 trigger of the link table already refuses every link at any isolation level other than READ COMMITTED, for every pair, so this guard only ever reads at READ COMMITTED.
-- Clause 1 cannot fire while no record exists. Clause 2 depends only on stored journals and the flow mode; no production flow writes a journal under the revenue key (production registers no accounting effect), so nothing possible in production today is
-- refused; every legacy link kind 1 to 4 is accepted and so is a link into an invoice of invoice-based or direct mode, or into a separate-mode invoice that has no revenue journal.

CREATE TABLE {{AccountingEventRecord}} (
    {{AccountingEventRecord.DocumentId}} uuid NOT NULL,
    {{AccountingEventRecord.EventKind}} smallint NOT NULL,
    {{AccountingEventRecord.Attempt}} integer NOT NULL,
    {{AccountingEventRecord.EventKey}} varchar(100) NOT NULL,
    {{AccountingEventRecord.MappingVersionId}} uuid NOT NULL,
    {{AccountingEventRecord.HolderAccountId}} uuid NOT NULL,
    {{AccountingEventRecord.CogsAccountId}} uuid NOT NULL,
    {{AccountingEventRecord.JournalEntryId}} uuid NOT NULL,
    {{AccountingEventRecord.RecordedAtUtc}} timestamptz NOT NULL,
    {{AccountingEventRecord.TxId}} bigint NOT NULL DEFAULT txid_current(),
    CONSTRAINT {{AccountingEventRecord.Pk}} PRIMARY KEY ({{AccountingEventRecord.DocumentId}}, {{AccountingEventRecord.EventKind}}, {{AccountingEventRecord.Attempt}}),
    CONSTRAINT {{AccountingEventRecord.UqJournal}} UNIQUE ({{AccountingEventRecord.JournalEntryId}}),
    CONSTRAINT {{AccountingEventRecord.FkDocument}} FOREIGN KEY ({{AccountingEventRecord.DocumentId}}) REFERENCES [[CommercialDocument.Table]] ([[CommercialDocument.Id]]),
    CONSTRAINT {{AccountingEventRecord.FkMappingVersion}} FOREIGN KEY ({{AccountingEventRecord.MappingVersionId}}) REFERENCES [[CommercialAccountingVersion.Table]] ([[CommercialAccountingVersion.Id]]),
    CONSTRAINT {{AccountingEventRecord.FkHolder}} FOREIGN KEY ({{AccountingEventRecord.HolderAccountId}}) REFERENCES [[Account.Table]] ([[Account.Id]]),
    CONSTRAINT {{AccountingEventRecord.FkCogs}} FOREIGN KEY ({{AccountingEventRecord.CogsAccountId}}) REFERENCES [[Account.Table]] ([[Account.Id]]),
    CONSTRAINT {{AccountingEventRecord.FkJournal}} FOREIGN KEY ({{AccountingEventRecord.JournalEntryId}}) REFERENCES [[JournalEntry.Table]] ([[JournalEntry.Id]]),
    CONSTRAINT {{AccountingEventRecord.CkValues}} CHECK (
        {{AccountingEventRecord.EventKind}} = 1 AND {{AccountingEventRecord.Attempt}} >= 1
        AND {{AccountingEventRecord.HolderAccountId}} <> {{AccountingEventRecord.CogsAccountId}}
        AND {{AccountingEventRecord.EventKey}} = 'commdoc:' || {{AccountingEventRecord.DocumentId}}::text || ':accounting:cogs'
    )
);

CREATE TABLE {{AccountingEventRecordLine}} (
    {{AccountingEventRecordLine.DocumentId}} uuid NOT NULL,
    {{AccountingEventRecordLine.EventKind}} smallint NOT NULL,
    {{AccountingEventRecordLine.Attempt}} integer NOT NULL,
    {{AccountingEventRecordLine.LineNo}} integer NOT NULL,
    {{AccountingEventRecordLine.EventId}} uuid NOT NULL,
    {{AccountingEventRecordLine.EventLineNo}} integer NOT NULL,
    {{AccountingEventRecordLine.LinkId}} uuid NULL,
    {{AccountingEventRecordLine.Quantity}} numeric(28,10) NOT NULL,
    {{AccountingEventRecordLine.KAmount}} numeric(28,6) NOT NULL,
    {{AccountingEventRecordLine.OtherAmount}} numeric(28,6) NOT NULL,
    {{AccountingEventRecordLine.IsFinal}} boolean NOT NULL,
    {{AccountingEventRecordLine.TxId}} bigint NOT NULL DEFAULT txid_current(),
    CONSTRAINT {{AccountingEventRecordLine.Pk}} PRIMARY KEY ({{AccountingEventRecordLine.DocumentId}}, {{AccountingEventRecordLine.EventKind}}, {{AccountingEventRecordLine.Attempt}}, {{AccountingEventRecordLine.LineNo}}),
    CONSTRAINT {{AccountingEventRecordLine.FkRecord}} FOREIGN KEY ({{AccountingEventRecordLine.DocumentId}}, {{AccountingEventRecordLine.EventKind}}, {{AccountingEventRecordLine.Attempt}}) REFERENCES {{AccountingEventRecord}} ({{AccountingEventRecord.DocumentId}}, {{AccountingEventRecord.EventKind}}, {{AccountingEventRecord.Attempt}}),
    CONSTRAINT {{AccountingEventRecordLine.FkEventLine}} FOREIGN KEY ({{AccountingEventRecordLine.EventId}}, {{AccountingEventRecordLine.EventLineNo}}) REFERENCES [[DocumentPhysicalEventLine.Table]] ([[DocumentPhysicalEventLine.EventId]], [[DocumentPhysicalEventLine.LineNo]]),
    CONSTRAINT {{AccountingEventRecordLine.FkLink}} FOREIGN KEY ({{AccountingEventRecordLine.LinkId}}) REFERENCES [[DocumentLink.Table]] ([[DocumentLink.Id]]),
    CONSTRAINT {{AccountingEventRecordLine.CkValues}} CHECK (
        {{AccountingEventRecordLine.LineNo}} BETWEEN 1 AND 10000 AND {{AccountingEventRecordLine.EventLineNo}} BETWEEN 1 AND 10000
        AND {{AccountingEventRecordLine.Quantity}} > 0 AND {{AccountingEventRecordLine.KAmount}} >= 0 AND {{AccountingEventRecordLine.OtherAmount}} >= 0
    )
);
CREATE UNIQUE INDEX {{AccountingEventRecordLine.UqSource}} ON {{AccountingEventRecordLine}} ({{AccountingEventRecordLine.DocumentId}}, {{AccountingEventRecordLine.EventKind}}, {{AccountingEventRecordLine.Attempt}}, {{AccountingEventRecordLine.EventId}}, {{AccountingEventRecordLine.EventLineNo}}, COALESCE({{AccountingEventRecordLine.LinkId}}, '00000000-0000-0000-0000-000000000000'::uuid));
CREATE INDEX {{AccountingEventRecordLine.IxEventLine}} ON {{AccountingEventRecordLine}} ({{AccountingEventRecordLine.EventId}}, {{AccountingEventRecordLine.EventLineNo}});
CREATE INDEX {{AccountingEventRecordLine.IxLink}} ON {{AccountingEventRecordLine}} ({{AccountingEventRecordLine.LinkId}});

-- the HEADER guard: append-only, same transaction id, READ COMMITTED, the attempt guard (LOCK FIRST), the journal, and M-6
CREATE FUNCTION {{AccountingEventRecord.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    maxn integer; pstatus smallint; jkey varchar; jstatus smallint;
BEGIN
    IF TG_LEVEL = 'STATEMENT' OR TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'accounting event records are append-only'; END IF;
    IF NEW.{{AccountingEventRecord.TxId}} <> txid_current() THEN RAISE EXCEPTION 'an accounting event record carries the id of the transaction that writes it'; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'an accounting event record is written at READ COMMITTED only'; END IF;
    PERFORM 1 FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] = NEW.{{AccountingEventRecord.DocumentId}} FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'an accounting event record names an existing document'; END IF;
    SELECT max(r.{{AccountingEventRecord.Attempt}}) INTO maxn FROM {{AccountingEventRecord}} r
     WHERE r.{{AccountingEventRecord.DocumentId}} = NEW.{{AccountingEventRecord.DocumentId}} AND r.{{AccountingEventRecord.EventKind}} = NEW.{{AccountingEventRecord.EventKind}};
    IF NEW.{{AccountingEventRecord.Attempt}} IS DISTINCT FROM COALESCE(maxn, 0) + 1 THEN RAISE EXCEPTION 'the attempts of an accounting event are contiguous from 1'; END IF;
    IF maxn IS NOT NULL THEN
        SELECT j.[[JournalEntry.Status]] INTO pstatus
          FROM {{AccountingEventRecord}} r JOIN [[JournalEntry.Table]] j ON j.[[JournalEntry.Id]] = r.{{AccountingEventRecord.JournalEntryId}}
         WHERE r.{{AccountingEventRecord.DocumentId}} = NEW.{{AccountingEventRecord.DocumentId}} AND r.{{AccountingEventRecord.EventKind}} = NEW.{{AccountingEventRecord.EventKind}} AND r.{{AccountingEventRecord.Attempt}} = maxn;
        IF pstatus IS DISTINCT FROM 6 THEN RAISE EXCEPTION 'a new attempt of an accounting event exists only when the journal of the previous attempt is cancelled'; END IF;
    END IF;
    SELECT j.[[JournalEntry.SourceKey]], j.[[JournalEntry.Status]] INTO jkey, jstatus FROM [[JournalEntry.Table]] j WHERE j.[[JournalEntry.Id]] = NEW.{{AccountingEventRecord.JournalEntryId}};
    IF jkey IS DISTINCT FROM NEW.{{AccountingEventRecord.EventKey}} THEN RAISE EXCEPTION 'the journal of an accounting event record carries its event key'; END IF;
    IF jstatus IS NULL OR jstatus NOT IN (1, 2, 3, 4) THEN RAISE EXCEPTION 'the journal of a new accounting event record is neither cancelled nor reversed'; END IF;
    IF EXISTS (SELECT 1 FROM [[DocumentPhysicalEvent.Table]] e JOIN [[DocumentPhysicalEventLine.Table]] l ON l.[[DocumentPhysicalEventLine.EventId]] = e.[[DocumentPhysicalEvent.Id]]
                WHERE e.[[DocumentPhysicalEvent.DocumentId]] = NEW.{{AccountingEventRecord.DocumentId}} AND e.[[DocumentPhysicalEvent.Kind]] = 1
                  AND EXISTS (SELECT 1 FROM [[StockPosting.Table]] p WHERE p.[[StockPosting.DocumentId]] = e.[[DocumentPhysicalEvent.StockDocumentId]])
                  AND NOT EXISTS (SELECT 1 FROM [[IssueLineRecord.Table]] x WHERE x.[[IssueLineRecord.EventId]] = l.[[DocumentPhysicalEventLine.EventId]] AND x.[[IssueLineRecord.EventLineNo]] = l.[[DocumentPhysicalEventLine.LineNo]])) THEN
        RAISE EXCEPTION 'every issued line of the document of an accounting event record has its issue line record';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{AccountingEventRecord.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{AccountingEventRecord}} FOR EACH ROW EXECUTE FUNCTION {{AccountingEventRecord.FnGuard}}();
CREATE TRIGGER {{AccountingEventRecord.TrTruncate}} BEFORE TRUNCATE ON {{AccountingEventRecord}} FOR EACH STATEMENT EXECUTE FUNCTION {{AccountingEventRecord.FnGuard}}();
REVOKE ALL ON TABLE {{AccountingEventRecord}} FROM PUBLIC;

-- the LINE guard: append-only, same transaction id, same transaction as its header, the issued line, the link
CREATE FUNCTION {{AccountingEventRecordLine.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    ekind smallint; edoc uuid; eline uuid; lkind smallint; ldoc uuid; lfrom uuid;
BEGIN
    IF TG_LEVEL = 'STATEMENT' OR TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'accounting event record lines are append-only'; END IF;
    IF NEW.{{AccountingEventRecordLine.TxId}} <> txid_current() THEN RAISE EXCEPTION 'an accounting event record line carries the id of the transaction that writes it'; END IF;
    PERFORM 1 FROM {{AccountingEventRecord}} h
     WHERE h.{{AccountingEventRecord.DocumentId}} = NEW.{{AccountingEventRecordLine.DocumentId}} AND h.{{AccountingEventRecord.EventKind}} = NEW.{{AccountingEventRecordLine.EventKind}} AND h.{{AccountingEventRecord.Attempt}} = NEW.{{AccountingEventRecordLine.Attempt}}
       AND h.xmin::text = (txid_current() & 4294967295)::text;
    IF NOT FOUND THEN RAISE EXCEPTION 'an accounting event record line is written only in the transaction that wrote its record'; END IF;
    SELECT e.[[DocumentPhysicalEvent.Kind]], e.[[DocumentPhysicalEvent.DocumentId]] INTO ekind, edoc FROM [[DocumentPhysicalEvent.Table]] e WHERE e.[[DocumentPhysicalEvent.Id]] = NEW.{{AccountingEventRecordLine.EventId}};
    IF ekind IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'an accounting event record line names an issued (outbound) event line'; END IF;
    IF NEW.{{AccountingEventRecordLine.LinkId}} IS NULL THEN
        IF edoc IS DISTINCT FROM NEW.{{AccountingEventRecordLine.DocumentId}} THEN RAISE EXCEPTION 'the issued line of an accounting event record line without a link belongs to the document of its record'; END IF;
    ELSE
        SELECT k.[[DocumentLink.Kind]], k.[[DocumentLink.ToDocumentId]], k.[[DocumentLink.FromLineId]] INTO lkind, ldoc, lfrom FROM [[DocumentLink.Table]] k WHERE k.[[DocumentLink.Id]] = NEW.{{AccountingEventRecordLine.LinkId}};
        SELECT x.[[DocumentPhysicalEventLine.DocumentLineId]] INTO eline FROM [[DocumentPhysicalEventLine.Table]] x
         WHERE x.[[DocumentPhysicalEventLine.EventId]] = NEW.{{AccountingEventRecordLine.EventId}} AND x.[[DocumentPhysicalEventLine.LineNo]] = NEW.{{AccountingEventRecordLine.EventLineNo}};
        IF lkind NOT IN (2, 3) OR ldoc IS DISTINCT FROM NEW.{{AccountingEventRecordLine.DocumentId}} OR lfrom IS DISTINCT FROM eline THEN
            RAISE EXCEPTION 'the link of an accounting event record line joins the issued line to the document of its record';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{AccountingEventRecordLine.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{AccountingEventRecordLine}} FOR EACH ROW EXECUTE FUNCTION {{AccountingEventRecordLine.FnGuard}}();
CREATE TRIGGER {{AccountingEventRecordLine.TrTruncate}} BEFORE TRUNCATE ON {{AccountingEventRecordLine}} FOR EACH STATEMENT EXECUTE FUNCTION {{AccountingEventRecordLine.FnGuard}}();
REVOKE ALL ON TABLE {{AccountingEventRecordLine}} FROM PUBLIC;

-- CHECK AT COMMIT of one attempt (read-only): lines exist, the journal carries the key, is balanced, and the attribution amounts equal its debit total
CREATE FUNCTION {{AccountingEventRecord.FnCheck}}(p_document uuid, p_kind smallint, p_attempt integer) RETURNS void LANGUAGE plpgsql AS $$
DECLARE
    jid uuid; ekey varchar; jkey varchar; nlines bigint; recorded numeric; debit numeric; credit numeric;
BEGIN
    SELECT r.{{AccountingEventRecord.JournalEntryId}}, r.{{AccountingEventRecord.EventKey}} INTO jid, ekey FROM {{AccountingEventRecord}} r
     WHERE r.{{AccountingEventRecord.DocumentId}} = p_document AND r.{{AccountingEventRecord.EventKind}} = p_kind AND r.{{AccountingEventRecord.Attempt}} = p_attempt;
    IF NOT FOUND THEN RAISE EXCEPTION 'an accounting event record line names its record'; END IF;
    SELECT count(*), COALESCE(sum(l.{{AccountingEventRecordLine.KAmount}} + l.{{AccountingEventRecordLine.OtherAmount}}), 0) INTO nlines, recorded FROM {{AccountingEventRecordLine}} l
     WHERE l.{{AccountingEventRecordLine.DocumentId}} = p_document AND l.{{AccountingEventRecordLine.EventKind}} = p_kind AND l.{{AccountingEventRecordLine.Attempt}} = p_attempt;
    IF nlines = 0 THEN RAISE EXCEPTION 'an accounting event record has attribution lines'; END IF;
    SELECT j.[[JournalEntry.SourceKey]] INTO jkey FROM [[JournalEntry.Table]] j WHERE j.[[JournalEntry.Id]] = jid;
    IF jkey IS DISTINCT FROM ekey THEN RAISE EXCEPTION 'the journal of an accounting event record carries its event key'; END IF;
    SELECT COALESCE(sum(x.[[JournalLine.BaseDebit]]), 0), COALESCE(sum(x.[[JournalLine.BaseCredit]]), 0) INTO debit, credit FROM [[JournalLine.Table]] x WHERE x.[[JournalLine.Entry]] = jid;
    IF debit <> credit THEN RAISE EXCEPTION 'the journal of an accounting event record is balanced'; END IF;
    IF debit <> recorded THEN RAISE EXCEPTION 'the attribution amounts of an accounting event record equal the debit total of its journal'; END IF;
END;
$$;

CREATE FUNCTION {{AccountingEventRecord.FnCheckTrigger}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM {{AccountingEventRecord.FnCheck}}(NEW.{{AccountingEventRecord.DocumentId}}, NEW.{{AccountingEventRecord.EventKind}}, NEW.{{AccountingEventRecord.Attempt}});
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{AccountingEventRecord.TrCheck}} AFTER INSERT ON {{AccountingEventRecord}} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{AccountingEventRecord.FnCheckTrigger}}();

CREATE FUNCTION {{AccountingEventRecordLine.FnCheckTrigger}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM {{AccountingEventRecord.FnCheck}}(NEW.{{AccountingEventRecordLine.DocumentId}}, NEW.{{AccountingEventRecordLine.EventKind}}, NEW.{{AccountingEventRecordLine.Attempt}});
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{AccountingEventRecordLine.TrCheck}} AFTER INSERT ON {{AccountingEventRecordLine}} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{AccountingEventRecordLine.FnCheckTrigger}}();

-- the LATE-LINK GUARD on the document link table (Invoices links only; the 0030 and 0045 lock order; read-only after the locks)
CREATE FUNCTION {{LateLinkGuard.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    tmode smallint;
BEGIN
    IF NEW.[[DocumentLink.Kind]] <> 2 THEN RETURN NEW; END IF;
    PERFORM 1 FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] IN (NEW.[[DocumentLink.FromDocumentId]], NEW.[[DocumentLink.ToDocumentId]]) ORDER BY d.[[CommercialDocument.Id]] FOR SHARE;
    PERFORM 1 FROM [[CommercialDocumentLine.Table]] l WHERE l.[[CommercialDocumentLine.Id]] IN (NEW.[[DocumentLink.FromLineId]], NEW.[[DocumentLink.ToLineId]]) ORDER BY l.[[CommercialDocumentLine.Id]] FOR NO KEY UPDATE;
    SELECT d.[[CommercialDocument.Mode]] INTO tmode FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] = NEW.[[DocumentLink.ToDocumentId]];
    IF EXISTS (SELECT 1 FROM {{AccountingEventRecord}} r JOIN [[JournalEntry.Table]] j ON j.[[JournalEntry.Id]] = r.{{AccountingEventRecord.JournalEntryId}}
                WHERE r.{{AccountingEventRecord.DocumentId}} = NEW.[[DocumentLink.ToDocumentId]] AND j.[[JournalEntry.Status]] <> 6) THEN
        RAISE EXCEPTION 'an invoice link is never added after the cost of goods sold reclassification of the invoice is recorded';
    END IF;
    IF tmode = 2 AND EXISTS (SELECT 1 FROM [[JournalEntry.Table]] j WHERE j.[[JournalEntry.SourceKey]] = 'commdoc:' || NEW.[[DocumentLink.ToDocumentId]]::text || ':accounting:revenue' AND j.[[JournalEntry.Status]] <> 6) THEN
        RAISE EXCEPTION 'an invoice link is never added to a separate-mode invoice whose revenue is already posted';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{LateLinkGuard.TrGuard}} BEFORE INSERT ON [[DocumentLink.Table]] FOR EACH ROW EXECUTE FUNCTION {{LateLinkGuard.FnGuard}}();
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.accounting-event-record.v1:" + token).digest("hex").slice(0, 8);

function existingNames() {
  const names = new Set();
  const scan = (dir) => {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
      const p = path.join(dir, e.name);
      if (e.isDirectory()) { if (e.name !== "bin" && e.name !== "obj") scan(p); continue; }
      if (p === outSql || p === outCs) continue;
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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0052-accounting-event-record.cjs for the company migration of the accounting event record of the commercial cost of goods sold reclassification (S4d3-5g, D-336, D-354, D-372). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// The entities name the two new tables with their columns, constraints, indexes, functions and triggers; LateLinkGuard names the late-link function and its trigger (attached to the document link table).\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> AccountingEventRecordMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated accounting-event-record schema differs from the committed files"); process.exit(1); }
  console.log("accounting-event-record schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
