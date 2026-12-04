#!/usr/bin/env node
// Deterministic generator for the company migration of the revenue recognition and unbilled reconciliation record, the cancellation database guard and the reconciliation late-link guard (Phase 3.13 S4d-6c, designs
// docs/PHASE-3.13-S4D-6-DESIGN.md section 3.4 and docs/PHASE-3.13-S4D-6-ZERO-VALUE-ADDENDUM.md, owner decisions D-336, D-354, the owner answer OWNER-S4D-6-ZERO-VALUE (2026-12-03) and D-394; number 0053, allocated by merge order; to renumber,
// change MIGRATION below and rename the committed SQL file; the name seed does NOT contain the number).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{RevenueRecognitionRecord.FnGuard}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.revenue-recognition-record.v1:" + token)
// (same rules as tools/schema/company-0052-accounting-event-record.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist are written [[Entity.Name]] and resolved from the committed
// generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0053-revenue-recognition-record.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0053";   // company migration number (merge order); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_revenue_recognition_record.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.RevenueRecognitionRecord.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map(["CompanySchema.Accounts.cs", "CompanySchema.AccountingEventRecord.cs", "CompanySchema.CommercialAccounting.cs", "CompanySchema.Inventory.cs", "CompanySchema.Commercial.cs", "CompanySchema.DocumentLink.cs", "CompanySchema.ExecutionIntegrity.cs", "CompanySchema.IssueLineRecord.cs",
  "CompanySchema.PhysicalEvent.cs", "CompanySchema.StockPosting.cs", "CompanySchema.LedgerJournal.cs"].flatMap((f) => [...parseDictionary(f)]));
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE (outside the SQL template, the generated SQL is unchanged by it): like the 0044, 0045, 0049, 0050, 0051 and 0052 functions, the trigger functions are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are
// safe only because the runtime role holds no CREATE and no TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise). They use no dynamic SQL. The only explicit locks are the ones the design names: the header guard locks the
// document row FOR UPDATE before it reads the maximum attempt (0052 precedent), the kind 2 line guard locks the delivery line FOR NO KEY UPDATE (the 0045 order) before it reads the recognition, and the late-link function takes the 0030 / 0045 / 0052
// lock order (documents FOR SHARE in id order, then lines FOR NO KEY UPDATE in id order).
const TEMPLATE = `-- Migration ${MIGRATION}: the revenue recognition and unbilled reconciliation record, the cancellation database guard and the reconciliation late-link guard (Phase 3.13 S4d-6c, designs docs/PHASE-3.13-S4D-6-DESIGN.md section 3.4 and
-- docs/PHASE-3.13-S4D-6-ZERO-VALUE-ADDENDUM.md sections 2 to 4, owner decisions D-336, D-354 and the owner answer OWNER-S4D-6-ZERO-VALUE of 2026-12-03 (option 2), decision D-394).
-- Forward-only and ADDITIVE: TWO new append-only tables with their structural guards, ONE DEFERRED outcome-aware check on both, ONE new BEFORE INSERT trigger on the document link table (the reconciliation late-link guard) and ONE new BEFORE UPDATE
-- trigger on the commercial document table (the cancellation guard). No existing function, trigger, constraint, table or row is replaced, dropped, read for change or modified; nothing is seeded and nothing is backfilled. Nothing writes to these
-- tables yet (production behaviour is unchanged: ClearingEnabled stays false, nothing activates it).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0053-revenue-recognition-record.cjs (logical dictionary: CompanySchema.RevenueRecognitionRecord.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (1): the RECOGNIZED-AMOUNT / INVOICE-LINK RECORD, designed for re-creation like 0052. A HEADER row per ATTEMPT, UNIQUE per (document, event kind, attempt), attempts contiguous from 1. Event kind 1 = REVENUE RECOGNITION of a revenue carrier
-- (a delivery of a separate-mode pair, or a direct-mode invoice; its key is commdoc:<document>:accounting:revenue); event kind 2 = UNBILLED RECONCILIATION of a separate-mode invoice (its key is commdoc:<document>:accounting:reconciliation).
-- EXPLICIT OUTCOME (addendum section 3): outcome 1 = JOURNALED (the journal is the proof: NOT NULL, UNIQUE, exists, carries the event key, neither cancelled nor reversed at insert); outcome 2 = NO_JOURNAL_ZERO_VALUE (the planner returned
-- NoJournalRequired: journal NULL and a zero_reason of 1 = zero net recognition, 2 = zero release of a reconciliation, 3 = rounded share or zero remainder of a valued line; reason 2 exactly for kind 2). The outcome is fixed at INSERT and the table is
-- append-only, so a record can never change its meaning. A new attempt exists only when the previous attempt is an outcome 1 record whose journal is CANCELLED (a Reversed journal keeps its key; an outcome 2 record is never superseded).
-- LINES (one table for both kinds): kind 1 lines name the document line recognised, its quantity, gross, discount and net (net = gross minus discount) and the final flag, and, for a STOCK-BEARING (goods) line, the outbound physical event line (0051 / 0052
-- precedent); a non-goods line has NO event line (the NULL-versus-goods rule reads other tables, so it is a trigger guard, never a CHECK). Kind 2 lines name the Invoices link (kind 2, into the document of the record), the invoice line, the reconciled kind 1
-- line (its delivery line is the one the link leaves), the reconciled quantity (the link quantity), the released amount (>= 0: cumulative rounding legitimately releases 0 on a non-final link) and the final flag.
-- STRUCTURAL GUARDS of every header (BEFORE INSERT; the same function refuses UPDATE, DELETE and TRUNCATE): append-only; carries the id of the writing transaction; READ COMMITTED only; the document row is locked FOR UPDATE FIRST (0052 precedent) and must
-- be APPROVED, its mode is the stored mode, a kind 1 record belongs to an executing document (a delivery, or a direct-mode invoice) and a kind 2 record to a separate-mode invoice; contiguous attempts; outcome 1 checks the journal; outcome 2 refuses when ANY
-- journal that is not cancelled exists under the key of the record.
-- STRUCTURAL GUARDS of every line (BEFORE INSERT; the same function refuses UPDATE, DELETE and TRUNCATE): append-only; written ONLY in the transaction that wrote its header (the xmin precedent of 0022, 0049, 0051 and 0052); an outcome 2 line has amount 0.
-- Kind 1: the document line belongs to the document of the record and the recorded quantity is its whole quantity; a goods line names an outbound event line of the same document and the same document line with the same quantity, a non-goods line names none;
-- no other LIVE record line names the same document line or event line. Kind 2: the link is an Invoices link into the invoice line of the document of the record with the recorded quantity; the reconciled kind 1 line is the delivery line the link leaves;
-- the delivery line is locked FOR NO KEY UPDATE (the 0045 order) and THEN the recognition must be live (outcome 1: its journal is POSTED and no journal that is not cancelled reverses it; outcome 2: nothing further); the delivery line has no return link;
-- the cumulative reconciled quantity and amount of that delivery line over all LIVE attempts never exceed the recognition; the final flag is exactly (cumulative quantity = recognised quantity) and a final line brings the cumulative amount to exactly the recognised
-- net (no residual can strand in the unbilled account). The cumulative-rounding amount of a non-final link is judged by the service and the pure judge, not re-derived here.
-- CHECK AT COMMIT (DEFERRED, on the header and on every line, one new function): the record has lines; outcome 1: the journal carries the key, is balanced and its debit total equals the recorded amount (kind 1 under gross presentation: the gross, else the net
-- or the released amount); outcome 2: the journal is NULL, every amount is 0 (the gross too under gross presentation: a fully discounted gross-presentation line is a non-zero event that needs a journal) and no journal that is not cancelled exists under the key. Checking after the last line means SET CONSTRAINTS ALL IMMEDIATE can only move the check, never skip it.
--
-- WHAT THIS IS (2): the RECONCILIATION LATE-LINK GUARD (its own D-354 ledger row). A NEW function and a NEW BEFORE INSERT trigger on the document link table (the 0030, 0045 and 0052 functions are not replaced and their triggers are not touched). For an Invoices
-- (kind 2) link ONLY it refuses the link when the invoice has a journal under its reconciliation key that is not cancelled, or a LIVE kind 2 record header of EITHER outcome. Same lock order as 0030, 0045 and 0052 (the two documents FOR SHARE in id order, then the
-- two lines FOR NO KEY UPDATE in id order, before anything is read), read-only afterwards, so the result does not depend on the firing order of the BEFORE INSERT triggers of the table.
--
-- WHAT THIS IS (3): the CANCELLATION GUARD (D-354 ledger row, plan risk 9), the exact shape of 0044: a NEW function and a NEW BEFORE UPDATE trigger on the commercial document table. An APPROVED document cannot leave the approved status or change its party,
-- currency, date or mode when a journal that is not cancelled exists under ANY of its three accounting keys (revenue, reconciliation, cogs; equality lookups on the source key index, no LIKE), or a LIVE header of the 0052 record or of this migration exists
-- (an outcome 2 header is live for good). As in 0044, READ COMMITTED is required only when the status leaves Approved. A cancelled journal frees the key. The guard is strict only on documents that have an accounting effect; production writes none today.

CREATE TABLE {{RevenueRecognitionRecord}} (
    {{RevenueRecognitionRecord.DocumentId}} uuid NOT NULL,
    {{RevenueRecognitionRecord.EventKind}} smallint NOT NULL,
    {{RevenueRecognitionRecord.Attempt}} integer NOT NULL,
    {{RevenueRecognitionRecord.EventKey}} varchar(100) NOT NULL,
    {{RevenueRecognitionRecord.Outcome}} smallint NOT NULL,
    {{RevenueRecognitionRecord.ZeroReason}} smallint NULL,
    {{RevenueRecognitionRecord.Mode}} smallint NOT NULL,
    {{RevenueRecognitionRecord.Presentation}} smallint NOT NULL,
    {{RevenueRecognitionRecord.MappingVersionId}} uuid NOT NULL,
    {{RevenueRecognitionRecord.ReceivableAccountId}} uuid NOT NULL,
    {{RevenueRecognitionRecord.UnbilledAccountId}} uuid NULL,
    {{RevenueRecognitionRecord.JournalEntryId}} uuid NULL,
    {{RevenueRecognitionRecord.CreatedBy}} uuid NOT NULL,
    {{RevenueRecognitionRecord.RecordedAtUtc}} timestamptz NOT NULL,
    {{RevenueRecognitionRecord.TxId}} bigint NOT NULL DEFAULT txid_current(),
    CONSTRAINT {{RevenueRecognitionRecord.Pk}} PRIMARY KEY ({{RevenueRecognitionRecord.DocumentId}}, {{RevenueRecognitionRecord.EventKind}}, {{RevenueRecognitionRecord.Attempt}}),
    CONSTRAINT {{RevenueRecognitionRecord.UqJournal}} UNIQUE ({{RevenueRecognitionRecord.JournalEntryId}}),
    CONSTRAINT {{RevenueRecognitionRecord.FkDocument}} FOREIGN KEY ({{RevenueRecognitionRecord.DocumentId}}) REFERENCES [[CommercialDocument.Table]] ([[CommercialDocument.Id]]),
    CONSTRAINT {{RevenueRecognitionRecord.FkMappingVersion}} FOREIGN KEY ({{RevenueRecognitionRecord.MappingVersionId}}) REFERENCES [[CommercialAccountingVersion.Table]] ([[CommercialAccountingVersion.Id]]),
    CONSTRAINT {{RevenueRecognitionRecord.FkReceivable}} FOREIGN KEY ({{RevenueRecognitionRecord.ReceivableAccountId}}) REFERENCES [[Account.Table]] ([[Account.Id]]),
    CONSTRAINT {{RevenueRecognitionRecord.FkUnbilled}} FOREIGN KEY ({{RevenueRecognitionRecord.UnbilledAccountId}}) REFERENCES [[Account.Table]] ([[Account.Id]]),
    CONSTRAINT {{RevenueRecognitionRecord.FkJournal}} FOREIGN KEY ({{RevenueRecognitionRecord.JournalEntryId}}) REFERENCES [[JournalEntry.Table]] ([[JournalEntry.Id]]),
    CONSTRAINT {{RevenueRecognitionRecord.CkValues}} CHECK (
        {{RevenueRecognitionRecord.EventKind}} IN (1, 2) AND {{RevenueRecognitionRecord.Attempt}} >= 1
        AND {{RevenueRecognitionRecord.Outcome}} IN (1, 2) AND {{RevenueRecognitionRecord.Mode}} IN (1, 2) AND {{RevenueRecognitionRecord.Presentation}} IN (1, 2)
        AND (({{RevenueRecognitionRecord.EventKind}} = 1 AND {{RevenueRecognitionRecord.EventKey}} = 'commdoc:' || {{RevenueRecognitionRecord.DocumentId}}::text || ':accounting:revenue')
          OR ({{RevenueRecognitionRecord.EventKind}} = 2 AND {{RevenueRecognitionRecord.EventKey}} = 'commdoc:' || {{RevenueRecognitionRecord.DocumentId}}::text || ':accounting:reconciliation'))
    ),
    CONSTRAINT {{RevenueRecognitionRecord.CkOutcome}} CHECK (
        ({{RevenueRecognitionRecord.Outcome}} = 1 AND {{RevenueRecognitionRecord.JournalEntryId}} IS NOT NULL AND {{RevenueRecognitionRecord.ZeroReason}} IS NULL)
        OR ({{RevenueRecognitionRecord.Outcome}} = 2 AND {{RevenueRecognitionRecord.JournalEntryId}} IS NULL AND {{RevenueRecognitionRecord.ZeroReason}} IS NOT NULL AND {{RevenueRecognitionRecord.ZeroReason}} IN (1, 2, 3)
            AND (({{RevenueRecognitionRecord.EventKind}} = 2) = ({{RevenueRecognitionRecord.ZeroReason}} = 2)))
    ),
    CONSTRAINT {{RevenueRecognitionRecord.CkAccounts}} CHECK (
        ({{RevenueRecognitionRecord.UnbilledAccountId}} IS NULL OR {{RevenueRecognitionRecord.UnbilledAccountId}} <> {{RevenueRecognitionRecord.ReceivableAccountId}})
        AND (({{RevenueRecognitionRecord.EventKind}} = 1 AND (({{RevenueRecognitionRecord.Mode}} = 1 AND {{RevenueRecognitionRecord.UnbilledAccountId}} IS NULL)
                                                           OR ({{RevenueRecognitionRecord.Mode}} = 2 AND {{RevenueRecognitionRecord.UnbilledAccountId}} IS NOT NULL)))
          OR ({{RevenueRecognitionRecord.EventKind}} = 2 AND {{RevenueRecognitionRecord.Mode}} = 2 AND {{RevenueRecognitionRecord.UnbilledAccountId}} IS NULL))
    )
);

CREATE TABLE {{RevenueRecognitionRecordLine}} (
    {{RevenueRecognitionRecordLine.DocumentId}} uuid NOT NULL,
    {{RevenueRecognitionRecordLine.EventKind}} smallint NOT NULL,
    {{RevenueRecognitionRecordLine.Attempt}} integer NOT NULL,
    {{RevenueRecognitionRecordLine.LineNo}} integer NOT NULL,
    {{RevenueRecognitionRecordLine.DocumentLineId}} uuid NOT NULL,
    {{RevenueRecognitionRecordLine.EventId}} uuid NULL,
    {{RevenueRecognitionRecordLine.EventLineNo}} integer NULL,
    {{RevenueRecognitionRecordLine.LinkId}} uuid NULL,
    {{RevenueRecognitionRecordLine.RecDocumentId}} uuid NULL,
    {{RevenueRecognitionRecordLine.RecEventKind}} smallint NULL,
    {{RevenueRecognitionRecordLine.RecAttempt}} integer NULL,
    {{RevenueRecognitionRecordLine.RecLineNo}} integer NULL,
    {{RevenueRecognitionRecordLine.Quantity}} numeric(28,10) NOT NULL,
    {{RevenueRecognitionRecordLine.Gross}} numeric(28,6) NULL,
    {{RevenueRecognitionRecordLine.Discount}} numeric(28,6) NULL,
    {{RevenueRecognitionRecordLine.Amount}} numeric(28,6) NOT NULL,
    {{RevenueRecognitionRecordLine.IsFinal}} boolean NOT NULL,
    {{RevenueRecognitionRecordLine.TxId}} bigint NOT NULL DEFAULT txid_current(),
    CONSTRAINT {{RevenueRecognitionRecordLine.Pk}} PRIMARY KEY ({{RevenueRecognitionRecordLine.DocumentId}}, {{RevenueRecognitionRecordLine.EventKind}}, {{RevenueRecognitionRecordLine.Attempt}}, {{RevenueRecognitionRecordLine.LineNo}}),
    CONSTRAINT {{RevenueRecognitionRecordLine.FkRecord}} FOREIGN KEY ({{RevenueRecognitionRecordLine.DocumentId}}, {{RevenueRecognitionRecordLine.EventKind}}, {{RevenueRecognitionRecordLine.Attempt}}) REFERENCES {{RevenueRecognitionRecord}} ({{RevenueRecognitionRecord.DocumentId}}, {{RevenueRecognitionRecord.EventKind}}, {{RevenueRecognitionRecord.Attempt}}),
    CONSTRAINT {{RevenueRecognitionRecordLine.FkDocumentLine}} FOREIGN KEY ({{RevenueRecognitionRecordLine.DocumentLineId}}) REFERENCES [[CommercialDocumentLine.Table]] ([[CommercialDocumentLine.Id]]),
    CONSTRAINT {{RevenueRecognitionRecordLine.FkEventLine}} FOREIGN KEY ({{RevenueRecognitionRecordLine.EventId}}, {{RevenueRecognitionRecordLine.EventLineNo}}) REFERENCES [[DocumentPhysicalEventLine.Table]] ([[DocumentPhysicalEventLine.EventId]], [[DocumentPhysicalEventLine.LineNo]]),
    CONSTRAINT {{RevenueRecognitionRecordLine.FkLink}} FOREIGN KEY ({{RevenueRecognitionRecordLine.LinkId}}) REFERENCES [[DocumentLink.Table]] ([[DocumentLink.Id]]),
    CONSTRAINT {{RevenueRecognitionRecordLine.FkRecognition}} FOREIGN KEY ({{RevenueRecognitionRecordLine.RecDocumentId}}, {{RevenueRecognitionRecordLine.RecEventKind}}, {{RevenueRecognitionRecordLine.RecAttempt}}, {{RevenueRecognitionRecordLine.RecLineNo}}) REFERENCES {{RevenueRecognitionRecordLine}} ({{RevenueRecognitionRecordLine.DocumentId}}, {{RevenueRecognitionRecordLine.EventKind}}, {{RevenueRecognitionRecordLine.Attempt}}, {{RevenueRecognitionRecordLine.LineNo}}),
    CONSTRAINT {{RevenueRecognitionRecordLine.CkValues}} CHECK (
        {{RevenueRecognitionRecordLine.LineNo}} BETWEEN 1 AND 10000 AND {{RevenueRecognitionRecordLine.Quantity}} > 0
        AND ({{RevenueRecognitionRecordLine.EventId}} IS NULL) = ({{RevenueRecognitionRecordLine.EventLineNo}} IS NULL)
        AND ({{RevenueRecognitionRecordLine.EventLineNo}} IS NULL OR {{RevenueRecognitionRecordLine.EventLineNo}} BETWEEN 1 AND 10000)
        AND (
            ({{RevenueRecognitionRecordLine.EventKind}} = 1 AND {{RevenueRecognitionRecordLine.LinkId}} IS NULL AND {{RevenueRecognitionRecordLine.RecDocumentId}} IS NULL AND {{RevenueRecognitionRecordLine.RecEventKind}} IS NULL
                AND {{RevenueRecognitionRecordLine.RecAttempt}} IS NULL AND {{RevenueRecognitionRecordLine.RecLineNo}} IS NULL
                AND {{RevenueRecognitionRecordLine.Gross}} IS NOT NULL AND {{RevenueRecognitionRecordLine.Discount}} IS NOT NULL AND {{RevenueRecognitionRecordLine.Gross}} >= 0 AND {{RevenueRecognitionRecordLine.Discount}} >= 0
                AND {{RevenueRecognitionRecordLine.Discount}} <= {{RevenueRecognitionRecordLine.Gross}} AND {{RevenueRecognitionRecordLine.Amount}} = {{RevenueRecognitionRecordLine.Gross}} - {{RevenueRecognitionRecordLine.Discount}})
            OR ({{RevenueRecognitionRecordLine.EventKind}} = 2 AND {{RevenueRecognitionRecordLine.LinkId}} IS NOT NULL AND {{RevenueRecognitionRecordLine.RecDocumentId}} IS NOT NULL AND {{RevenueRecognitionRecordLine.RecEventKind}} = 1
                AND {{RevenueRecognitionRecordLine.RecAttempt}} IS NOT NULL AND {{RevenueRecognitionRecordLine.RecLineNo}} IS NOT NULL AND {{RevenueRecognitionRecordLine.EventId}} IS NULL
                AND {{RevenueRecognitionRecordLine.Gross}} IS NULL AND {{RevenueRecognitionRecordLine.Discount}} IS NULL AND {{RevenueRecognitionRecordLine.Amount}} >= 0)
        )
    )
);
CREATE UNIQUE INDEX {{RevenueRecognitionRecordLine.UqSource}} ON {{RevenueRecognitionRecordLine}} ({{RevenueRecognitionRecordLine.DocumentId}}, {{RevenueRecognitionRecordLine.EventKind}}, {{RevenueRecognitionRecordLine.Attempt}}, {{RevenueRecognitionRecordLine.DocumentLineId}}, COALESCE({{RevenueRecognitionRecordLine.LinkId}}, '00000000-0000-0000-0000-000000000000'::uuid));
CREATE INDEX {{RevenueRecognitionRecordLine.IxDocumentLine}} ON {{RevenueRecognitionRecordLine}} ({{RevenueRecognitionRecordLine.DocumentLineId}});
CREATE INDEX {{RevenueRecognitionRecordLine.IxEventLine}} ON {{RevenueRecognitionRecordLine}} ({{RevenueRecognitionRecordLine.EventId}}, {{RevenueRecognitionRecordLine.EventLineNo}});
CREATE INDEX {{RevenueRecognitionRecordLine.IxLink}} ON {{RevenueRecognitionRecordLine}} ({{RevenueRecognitionRecordLine.LinkId}});
CREATE INDEX {{RevenueRecognitionRecordLine.IxRecognition}} ON {{RevenueRecognitionRecordLine}} ({{RevenueRecognitionRecordLine.RecDocumentId}}, {{RevenueRecognitionRecordLine.RecEventKind}}, {{RevenueRecognitionRecordLine.RecAttempt}}, {{RevenueRecognitionRecordLine.RecLineNo}});

-- the HEADER guard: append-only, same transaction id, READ COMMITTED, the document row locked FIRST, its status, mode and role, contiguous attempts, the journal (outcome 1) or no journal (outcome 2)
CREATE FUNCTION {{RevenueRecognitionRecord.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    maxn integer; pout smallint; pstatus smallint; jkey varchar; jstatus smallint; dstatus smallint; dmode smallint; drole smallint;
BEGIN
    IF TG_LEVEL = 'STATEMENT' OR TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'revenue recognition records are append-only'; END IF;
    IF NEW.{{RevenueRecognitionRecord.TxId}} <> txid_current() THEN RAISE EXCEPTION 'a revenue recognition record carries the id of the transaction that writes it'; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'a revenue recognition record is written at READ COMMITTED only'; END IF;
    SELECT d.[[CommercialDocument.Status]], d.[[CommercialDocument.Mode]], d.[[CommercialDocumentRole.PhysicalRole]] INTO dstatus, dmode, drole
      FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] = NEW.{{RevenueRecognitionRecord.DocumentId}} FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'a revenue recognition record names an existing document'; END IF;
    IF dstatus IS DISTINCT FROM 3 THEN RAISE EXCEPTION 'a revenue recognition record belongs to an approved document'; END IF;
    IF NEW.{{RevenueRecognitionRecord.Mode}} IS DISTINCT FROM dmode THEN RAISE EXCEPTION 'the mode of a revenue recognition record is the mode of its document'; END IF;
    IF NEW.{{RevenueRecognitionRecord.EventKind}} = 1 AND NOT (drole = 2 OR (drole = 1 AND dmode = 1)) THEN RAISE EXCEPTION 'a revenue recognition (kind 1) belongs to a delivery or to a direct-mode invoice'; END IF;
    IF NEW.{{RevenueRecognitionRecord.EventKind}} = 2 AND NOT (drole = 1 AND dmode = 2) THEN RAISE EXCEPTION 'an unbilled reconciliation (kind 2) belongs to a separate-mode invoice'; END IF;
    SELECT max(r.{{RevenueRecognitionRecord.Attempt}}) INTO maxn FROM {{RevenueRecognitionRecord}} r
     WHERE r.{{RevenueRecognitionRecord.DocumentId}} = NEW.{{RevenueRecognitionRecord.DocumentId}} AND r.{{RevenueRecognitionRecord.EventKind}} = NEW.{{RevenueRecognitionRecord.EventKind}};
    IF NEW.{{RevenueRecognitionRecord.Attempt}} IS DISTINCT FROM COALESCE(maxn, 0) + 1 THEN RAISE EXCEPTION 'the attempts of a revenue recognition record are contiguous from 1'; END IF;
    IF maxn IS NOT NULL THEN
        SELECT r.{{RevenueRecognitionRecord.Outcome}}, j.[[JournalEntry.Status]] INTO pout, pstatus
          FROM {{RevenueRecognitionRecord}} r LEFT JOIN [[JournalEntry.Table]] j ON j.[[JournalEntry.Id]] = r.{{RevenueRecognitionRecord.JournalEntryId}}
         WHERE r.{{RevenueRecognitionRecord.DocumentId}} = NEW.{{RevenueRecognitionRecord.DocumentId}} AND r.{{RevenueRecognitionRecord.EventKind}} = NEW.{{RevenueRecognitionRecord.EventKind}} AND r.{{RevenueRecognitionRecord.Attempt}} = maxn;
        IF pout IS DISTINCT FROM 1 OR pstatus IS DISTINCT FROM 6 THEN RAISE EXCEPTION 'a new attempt of a revenue recognition record exists only when the previous attempt is a journaled record whose journal is cancelled'; END IF;
    END IF;
    IF NEW.{{RevenueRecognitionRecord.Outcome}} = 1 THEN
        SELECT j.[[JournalEntry.SourceKey]], j.[[JournalEntry.Status]] INTO jkey, jstatus FROM [[JournalEntry.Table]] j WHERE j.[[JournalEntry.Id]] = NEW.{{RevenueRecognitionRecord.JournalEntryId}};
        IF jkey IS DISTINCT FROM NEW.{{RevenueRecognitionRecord.EventKey}} THEN RAISE EXCEPTION 'the journal of a revenue recognition record carries its event key'; END IF;
        IF jstatus IS NULL OR jstatus NOT IN (1, 2, 3, 4) THEN RAISE EXCEPTION 'the journal of a new revenue recognition record is neither cancelled nor reversed'; END IF;
    ELSE
        IF EXISTS (SELECT 1 FROM [[JournalEntry.Table]] j WHERE j.[[JournalEntry.SourceKey]] = NEW.{{RevenueRecognitionRecord.EventKey}} AND j.[[JournalEntry.Status]] <> 6) THEN
            RAISE EXCEPTION 'a zero-value revenue recognition record has no journal under its event key';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{RevenueRecognitionRecord.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{RevenueRecognitionRecord}} FOR EACH ROW EXECUTE FUNCTION {{RevenueRecognitionRecord.FnGuard}}();
CREATE TRIGGER {{RevenueRecognitionRecord.TrTruncate}} BEFORE TRUNCATE ON {{RevenueRecognitionRecord}} FOR EACH STATEMENT EXECUTE FUNCTION {{RevenueRecognitionRecord.FnGuard}}();
REVOKE ALL ON TABLE {{RevenueRecognitionRecord}} FROM PUBLIC;

-- the LINE guard: append-only, same transaction id, same transaction as its header, then the rules of kind 1 and kind 2
CREATE FUNCTION {{RevenueRecognitionRecordLine.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    hout smallint; ldoc uuid; lqty numeric; litem uuid; itype smallint;
    ekind smallint; edoc uuid; eline uuid; eqty numeric;
    lkkind smallint; lkfromdoc uuid; lkfromline uuid; lktodoc uuid; lktoline uuid; lkqty numeric;
    rdoc uuid; rline uuid; rqty numeric; ramount numeric; rout smallint; rjournal uuid; rstatus smallint; cumq numeric; cuma numeric;
BEGIN
    IF TG_LEVEL = 'STATEMENT' OR TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'revenue recognition record lines are append-only'; END IF;
    IF NEW.{{RevenueRecognitionRecordLine.TxId}} <> txid_current() THEN RAISE EXCEPTION 'a revenue recognition record line carries the id of the transaction that writes it'; END IF;
    SELECT h.{{RevenueRecognitionRecord.Outcome}} INTO hout FROM {{RevenueRecognitionRecord}} h
     WHERE h.{{RevenueRecognitionRecord.DocumentId}} = NEW.{{RevenueRecognitionRecordLine.DocumentId}} AND h.{{RevenueRecognitionRecord.EventKind}} = NEW.{{RevenueRecognitionRecordLine.EventKind}} AND h.{{RevenueRecognitionRecord.Attempt}} = NEW.{{RevenueRecognitionRecordLine.Attempt}}
       AND h.xmin::text = (txid_current() & 4294967295)::text;
    IF NOT FOUND THEN RAISE EXCEPTION 'a revenue recognition record line is written only in the transaction that wrote its record'; END IF;
    IF hout = 2 AND NEW.{{RevenueRecognitionRecordLine.Amount}} <> 0 THEN RAISE EXCEPTION 'a line of a zero-value revenue recognition record has amount 0'; END IF;
    SELECT l.[[CommercialDocumentLine.DocumentId]], l.[[CommercialDocumentLine.Quantity]], l.[[CommercialDocumentLine.ItemId]] INTO ldoc, lqty, litem
      FROM [[CommercialDocumentLine.Table]] l WHERE l.[[CommercialDocumentLine.Id]] = NEW.{{RevenueRecognitionRecordLine.DocumentLineId}};
    IF ldoc IS DISTINCT FROM NEW.{{RevenueRecognitionRecordLine.DocumentId}} THEN RAISE EXCEPTION 'a revenue recognition record line names a line of the document of its record'; END IF;
    IF NEW.{{RevenueRecognitionRecordLine.EventKind}} = 1 THEN
        IF NEW.{{RevenueRecognitionRecordLine.Quantity}} <> lqty THEN RAISE EXCEPTION 'a revenue recognition line carries the whole quantity of its document line'; END IF;
        SELECT i.[[Item.ItemType]] INTO itype FROM [[Item.Table]] i WHERE i.[[Item.Id]] = litem;
        IF itype = 1 THEN
            IF NEW.{{RevenueRecognitionRecordLine.EventId}} IS NULL THEN RAISE EXCEPTION 'a stock line of a revenue recognition record names its outbound event line'; END IF;
            SELECT e.[[DocumentPhysicalEvent.Kind]], e.[[DocumentPhysicalEvent.DocumentId]] INTO ekind, edoc FROM [[DocumentPhysicalEvent.Table]] e WHERE e.[[DocumentPhysicalEvent.Id]] = NEW.{{RevenueRecognitionRecordLine.EventId}};
            SELECT x.[[DocumentPhysicalEventLine.DocumentLineId]], x.[[DocumentPhysicalEventLine.Quantity]] INTO eline, eqty FROM [[DocumentPhysicalEventLine.Table]] x
             WHERE x.[[DocumentPhysicalEventLine.EventId]] = NEW.{{RevenueRecognitionRecordLine.EventId}} AND x.[[DocumentPhysicalEventLine.LineNo]] = NEW.{{RevenueRecognitionRecordLine.EventLineNo}};
            IF ekind IS DISTINCT FROM 1 OR edoc IS DISTINCT FROM NEW.{{RevenueRecognitionRecordLine.DocumentId}} OR eline IS DISTINCT FROM NEW.{{RevenueRecognitionRecordLine.DocumentLineId}} OR eqty IS DISTINCT FROM NEW.{{RevenueRecognitionRecordLine.Quantity}} THEN
                RAISE EXCEPTION 'the event line of a revenue recognition line is an outbound event line of the same document and the same document line with the same quantity';
            END IF;
        ELSE
            IF NEW.{{RevenueRecognitionRecordLine.EventId}} IS NOT NULL THEN RAISE EXCEPTION 'a non-stock line of a revenue recognition record names no event line'; END IF;
        END IF;
        IF EXISTS (SELECT 1 FROM {{RevenueRecognitionRecordLine}} o
                     JOIN {{RevenueRecognitionRecord}} oh ON oh.{{RevenueRecognitionRecord.DocumentId}} = o.{{RevenueRecognitionRecordLine.DocumentId}} AND oh.{{RevenueRecognitionRecord.EventKind}} = o.{{RevenueRecognitionRecordLine.EventKind}} AND oh.{{RevenueRecognitionRecord.Attempt}} = o.{{RevenueRecognitionRecordLine.Attempt}}
                     LEFT JOIN [[JournalEntry.Table]] oj ON oj.[[JournalEntry.Id]] = oh.{{RevenueRecognitionRecord.JournalEntryId}}
                    WHERE o.{{RevenueRecognitionRecordLine.EventKind}} = 1
                      AND (o.{{RevenueRecognitionRecordLine.DocumentLineId}} = NEW.{{RevenueRecognitionRecordLine.DocumentLineId}}
                           OR (NEW.{{RevenueRecognitionRecordLine.EventId}} IS NOT NULL AND o.{{RevenueRecognitionRecordLine.EventId}} = NEW.{{RevenueRecognitionRecordLine.EventId}} AND o.{{RevenueRecognitionRecordLine.EventLineNo}} = NEW.{{RevenueRecognitionRecordLine.EventLineNo}}))
                      AND o.{{RevenueRecognitionRecordLine.Attempt}} <> NEW.{{RevenueRecognitionRecordLine.Attempt}}
                      AND (oh.{{RevenueRecognitionRecord.Outcome}} = 2 OR oj.[[JournalEntry.Status]] <> 6)) THEN
            RAISE EXCEPTION 'a document line or event line has at most one live revenue recognition line';
        END IF;
    ELSE
        SELECT k.[[DocumentLink.Kind]], k.[[DocumentLink.FromDocumentId]], k.[[DocumentLink.FromLineId]], k.[[DocumentLink.ToDocumentId]], k.[[DocumentLink.ToLineId]], k.[[DocumentLink.Quantity]]
          INTO lkkind, lkfromdoc, lkfromline, lktodoc, lktoline, lkqty FROM [[DocumentLink.Table]] k WHERE k.[[DocumentLink.Id]] = NEW.{{RevenueRecognitionRecordLine.LinkId}};
        IF lkkind IS DISTINCT FROM 2 OR lktodoc IS DISTINCT FROM NEW.{{RevenueRecognitionRecordLine.DocumentId}} OR lktoline IS DISTINCT FROM NEW.{{RevenueRecognitionRecordLine.DocumentLineId}} OR lkqty IS DISTINCT FROM NEW.{{RevenueRecognitionRecordLine.Quantity}} THEN
            RAISE EXCEPTION 'the link of a reconciliation line is an Invoices link into the invoice line of the document of its record with the recorded quantity';
        END IF;
        SELECT r.{{RevenueRecognitionRecordLine.DocumentId}}, r.{{RevenueRecognitionRecordLine.DocumentLineId}} INTO rdoc, rline FROM {{RevenueRecognitionRecordLine}} r
         WHERE r.{{RevenueRecognitionRecordLine.DocumentId}} = NEW.{{RevenueRecognitionRecordLine.RecDocumentId}} AND r.{{RevenueRecognitionRecordLine.EventKind}} = NEW.{{RevenueRecognitionRecordLine.RecEventKind}}
           AND r.{{RevenueRecognitionRecordLine.Attempt}} = NEW.{{RevenueRecognitionRecordLine.RecAttempt}} AND r.{{RevenueRecognitionRecordLine.LineNo}} = NEW.{{RevenueRecognitionRecordLine.RecLineNo}};
        IF NOT FOUND OR rdoc IS DISTINCT FROM lkfromdoc OR rline IS DISTINCT FROM lkfromline THEN RAISE EXCEPTION 'a reconciliation line reconciles the delivery line its link leaves'; END IF;
        PERFORM 1 FROM [[CommercialDocumentLine.Table]] d WHERE d.[[CommercialDocumentLine.Id]] = rline FOR NO KEY UPDATE;
        SELECT r.{{RevenueRecognitionRecordLine.Quantity}}, r.{{RevenueRecognitionRecordLine.Amount}}, h.{{RevenueRecognitionRecord.Outcome}}, h.{{RevenueRecognitionRecord.JournalEntryId}} INTO rqty, ramount, rout, rjournal
          FROM {{RevenueRecognitionRecordLine}} r JOIN {{RevenueRecognitionRecord}} h ON h.{{RevenueRecognitionRecord.DocumentId}} = r.{{RevenueRecognitionRecordLine.DocumentId}} AND h.{{RevenueRecognitionRecord.EventKind}} = r.{{RevenueRecognitionRecordLine.EventKind}} AND h.{{RevenueRecognitionRecord.Attempt}} = r.{{RevenueRecognitionRecordLine.Attempt}}
         WHERE r.{{RevenueRecognitionRecordLine.DocumentId}} = NEW.{{RevenueRecognitionRecordLine.RecDocumentId}} AND r.{{RevenueRecognitionRecordLine.EventKind}} = NEW.{{RevenueRecognitionRecordLine.RecEventKind}}
           AND r.{{RevenueRecognitionRecordLine.Attempt}} = NEW.{{RevenueRecognitionRecordLine.RecAttempt}} AND r.{{RevenueRecognitionRecordLine.LineNo}} = NEW.{{RevenueRecognitionRecordLine.RecLineNo}};
        IF rout = 1 THEN
            SELECT j.[[JournalEntry.Status]] INTO rstatus FROM [[JournalEntry.Table]] j WHERE j.[[JournalEntry.Id]] = rjournal;
            IF rstatus IS DISTINCT FROM 4 THEN RAISE EXCEPTION 'the recognition a reconciliation line reconciles has a posted journal'; END IF;
            IF EXISTS (SELECT 1 FROM [[JournalEntry.Table]] j2 WHERE j2.[[JournalEntry.Reverses]] = rjournal AND j2.[[JournalEntry.Status]] <> 6) THEN
                RAISE EXCEPTION 'the recognition a reconciliation line reconciles is not being reversed';
            END IF;
        END IF;
        IF EXISTS (SELECT 1 FROM [[DocumentLink.Table]] k3 WHERE k3.[[DocumentLink.FromLineId]] = rline AND k3.[[DocumentLink.Kind]] = 3) THEN
            RAISE EXCEPTION 'a delivery line with a return link is not reconciled';
        END IF;
        SELECT COALESCE(sum(l2.{{RevenueRecognitionRecordLine.Quantity}}), 0), COALESCE(sum(l2.{{RevenueRecognitionRecordLine.Amount}}), 0) INTO cumq, cuma
          FROM {{RevenueRecognitionRecordLine}} l2
          JOIN {{RevenueRecognitionRecordLine}} r2 ON r2.{{RevenueRecognitionRecordLine.DocumentId}} = l2.{{RevenueRecognitionRecordLine.RecDocumentId}} AND r2.{{RevenueRecognitionRecordLine.EventKind}} = l2.{{RevenueRecognitionRecordLine.RecEventKind}}
               AND r2.{{RevenueRecognitionRecordLine.Attempt}} = l2.{{RevenueRecognitionRecordLine.RecAttempt}} AND r2.{{RevenueRecognitionRecordLine.LineNo}} = l2.{{RevenueRecognitionRecordLine.RecLineNo}}
          JOIN {{RevenueRecognitionRecord}} h2 ON h2.{{RevenueRecognitionRecord.DocumentId}} = l2.{{RevenueRecognitionRecordLine.DocumentId}} AND h2.{{RevenueRecognitionRecord.EventKind}} = l2.{{RevenueRecognitionRecordLine.EventKind}} AND h2.{{RevenueRecognitionRecord.Attempt}} = l2.{{RevenueRecognitionRecordLine.Attempt}}
          LEFT JOIN [[JournalEntry.Table]] j2 ON j2.[[JournalEntry.Id]] = h2.{{RevenueRecognitionRecord.JournalEntryId}}
         WHERE l2.{{RevenueRecognitionRecordLine.EventKind}} = 2 AND r2.{{RevenueRecognitionRecordLine.DocumentId}} = rdoc AND r2.{{RevenueRecognitionRecordLine.DocumentLineId}} = rline
           AND (h2.{{RevenueRecognitionRecord.Outcome}} = 2 OR j2.[[JournalEntry.Status]] <> 6);
        cumq := cumq + NEW.{{RevenueRecognitionRecordLine.Quantity}};
        cuma := cuma + NEW.{{RevenueRecognitionRecordLine.Amount}};
        IF cumq > rqty THEN RAISE EXCEPTION 'the reconciled quantity of a delivery line never exceeds its recognised quantity'; END IF;
        IF cuma > ramount THEN RAISE EXCEPTION 'the reconciled amount of a delivery line never exceeds its recognised net'; END IF;
        IF NEW.{{RevenueRecognitionRecordLine.IsFinal}} IS DISTINCT FROM (cumq = rqty) THEN RAISE EXCEPTION 'a reconciliation line is final exactly when the reconciled quantity equals the recognised quantity'; END IF;
        IF NEW.{{RevenueRecognitionRecordLine.IsFinal}} AND cuma <> ramount THEN RAISE EXCEPTION 'a final reconciliation line brings the reconciled amount to exactly the recognised net'; END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{RevenueRecognitionRecordLine.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{RevenueRecognitionRecordLine}} FOR EACH ROW EXECUTE FUNCTION {{RevenueRecognitionRecordLine.FnGuard}}();
CREATE TRIGGER {{RevenueRecognitionRecordLine.TrTruncate}} BEFORE TRUNCATE ON {{RevenueRecognitionRecordLine}} FOR EACH STATEMENT EXECUTE FUNCTION {{RevenueRecognitionRecordLine.FnGuard}}();
REVOKE ALL ON TABLE {{RevenueRecognitionRecordLine}} FROM PUBLIC;

-- CHECK AT COMMIT of one attempt (read-only): lines exist; outcome 1: the journal carries the key, is balanced and its debit total equals the recorded amount; outcome 2: no journal, every amount 0, no live journal under the key
CREATE FUNCTION {{RevenueRecognitionRecord.FnCheck}}(p_document uuid, p_kind smallint, p_attempt integer) RETURNS void LANGUAGE plpgsql AS $$
DECLARE
    hout smallint; jid uuid; ekey varchar; pres smallint; jkey varchar; nlines bigint; recorded numeric; netsum numeric; debit numeric; credit numeric;
BEGIN
    SELECT r.{{RevenueRecognitionRecord.Outcome}}, r.{{RevenueRecognitionRecord.JournalEntryId}}, r.{{RevenueRecognitionRecord.EventKey}}, r.{{RevenueRecognitionRecord.Presentation}} INTO hout, jid, ekey, pres FROM {{RevenueRecognitionRecord}} r
     WHERE r.{{RevenueRecognitionRecord.DocumentId}} = p_document AND r.{{RevenueRecognitionRecord.EventKind}} = p_kind AND r.{{RevenueRecognitionRecord.Attempt}} = p_attempt;
    IF NOT FOUND THEN RAISE EXCEPTION 'a revenue recognition record line names its record'; END IF;
    SELECT count(*), COALESCE(sum(CASE WHEN p_kind = 1 AND pres = 1 THEN l.{{RevenueRecognitionRecordLine.Gross}} ELSE l.{{RevenueRecognitionRecordLine.Amount}} END), 0), COALESCE(sum(l.{{RevenueRecognitionRecordLine.Amount}}), 0) INTO nlines, recorded, netsum
      FROM {{RevenueRecognitionRecordLine}} l
     WHERE l.{{RevenueRecognitionRecordLine.DocumentId}} = p_document AND l.{{RevenueRecognitionRecordLine.EventKind}} = p_kind AND l.{{RevenueRecognitionRecordLine.Attempt}} = p_attempt;
    IF nlines = 0 THEN RAISE EXCEPTION 'a revenue recognition record has lines'; END IF;
    IF hout = 1 THEN
        SELECT j.[[JournalEntry.SourceKey]] INTO jkey FROM [[JournalEntry.Table]] j WHERE j.[[JournalEntry.Id]] = jid;
        IF jkey IS DISTINCT FROM ekey THEN RAISE EXCEPTION 'the journal of a revenue recognition record carries its event key'; END IF;
        SELECT COALESCE(sum(x.[[JournalLine.BaseDebit]]), 0), COALESCE(sum(x.[[JournalLine.BaseCredit]]), 0) INTO debit, credit FROM [[JournalLine.Table]] x WHERE x.[[JournalLine.Entry]] = jid;
        IF debit <> credit THEN RAISE EXCEPTION 'the journal of a revenue recognition record is balanced'; END IF;
        IF debit <> recorded THEN RAISE EXCEPTION 'the recorded amounts of a revenue recognition record equal the debit total of its journal'; END IF;
    ELSE
        IF netsum <> 0 OR recorded <> 0 THEN RAISE EXCEPTION 'every amount of a zero-value revenue recognition record is zero'; END IF;
        IF EXISTS (SELECT 1 FROM [[JournalEntry.Table]] j WHERE j.[[JournalEntry.SourceKey]] = ekey AND j.[[JournalEntry.Status]] <> 6) THEN
            RAISE EXCEPTION 'a zero-value revenue recognition record has no journal under its event key';
        END IF;
    END IF;
END;
$$;

CREATE FUNCTION {{RevenueRecognitionRecord.FnCheckTrigger}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM {{RevenueRecognitionRecord.FnCheck}}(NEW.{{RevenueRecognitionRecord.DocumentId}}, NEW.{{RevenueRecognitionRecord.EventKind}}, NEW.{{RevenueRecognitionRecord.Attempt}});
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{RevenueRecognitionRecord.TrCheck}} AFTER INSERT ON {{RevenueRecognitionRecord}} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{RevenueRecognitionRecord.FnCheckTrigger}}();

CREATE FUNCTION {{RevenueRecognitionRecordLine.FnCheckTrigger}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM {{RevenueRecognitionRecord.FnCheck}}(NEW.{{RevenueRecognitionRecordLine.DocumentId}}, NEW.{{RevenueRecognitionRecordLine.EventKind}}, NEW.{{RevenueRecognitionRecordLine.Attempt}});
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{RevenueRecognitionRecordLine.TrCheck}} AFTER INSERT ON {{RevenueRecognitionRecordLine}} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{RevenueRecognitionRecordLine.FnCheckTrigger}}();

-- the RECONCILIATION LATE-LINK GUARD on the document link table (Invoices links only; the 0030, 0045 and 0052 lock order; read-only after the locks)
CREATE FUNCTION {{ReconciliationLateLinkGuard.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.[[DocumentLink.Kind]] <> 2 THEN RETURN NEW; END IF;
    PERFORM 1 FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] IN (NEW.[[DocumentLink.FromDocumentId]], NEW.[[DocumentLink.ToDocumentId]]) ORDER BY d.[[CommercialDocument.Id]] FOR SHARE;
    PERFORM 1 FROM [[CommercialDocumentLine.Table]] l WHERE l.[[CommercialDocumentLine.Id]] IN (NEW.[[DocumentLink.FromLineId]], NEW.[[DocumentLink.ToLineId]]) ORDER BY l.[[CommercialDocumentLine.Id]] FOR NO KEY UPDATE;
    IF EXISTS (SELECT 1 FROM [[JournalEntry.Table]] j WHERE j.[[JournalEntry.SourceKey]] = 'commdoc:' || NEW.[[DocumentLink.ToDocumentId]]::text || ':accounting:reconciliation' AND j.[[JournalEntry.Status]] <> 6) THEN
        RAISE EXCEPTION 'an invoice link is never added to an invoice whose unbilled reconciliation is already posted';
    END IF;
    IF EXISTS (SELECT 1 FROM {{RevenueRecognitionRecord}} r LEFT JOIN [[JournalEntry.Table]] j ON j.[[JournalEntry.Id]] = r.{{RevenueRecognitionRecord.JournalEntryId}}
                WHERE r.{{RevenueRecognitionRecord.DocumentId}} = NEW.[[DocumentLink.ToDocumentId]] AND r.{{RevenueRecognitionRecord.EventKind}} = 2 AND (r.{{RevenueRecognitionRecord.Outcome}} = 2 OR j.[[JournalEntry.Status]] <> 6)) THEN
        RAISE EXCEPTION 'an invoice link is never added after the unbilled reconciliation of the invoice is recorded';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{ReconciliationLateLinkGuard.TrGuard}} BEFORE INSERT ON [[DocumentLink.Table]] FOR EACH ROW EXECUTE FUNCTION {{ReconciliationLateLinkGuard.FnGuard}}();

-- the CANCELLATION GUARD on the commercial document table: the exact shape of 0044 (f_447fc22d), reading accounting facts. READ COMMITTED is required only when the status leaves approved
CREATE FUNCTION {{CommercialCancelGuard.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF OLD.[[CommercialDocument.Status]] = 3 AND (NEW.[[CommercialDocument.Status]] <> 3 OR NEW.[[CommercialDocument.PartyId]] IS DISTINCT FROM OLD.[[CommercialDocument.PartyId]]
       OR NEW.[[CommercialDocument.Currency]] IS DISTINCT FROM OLD.[[CommercialDocument.Currency]] OR NEW.[[CommercialDocument.DocumentDate]] IS DISTINCT FROM OLD.[[CommercialDocument.DocumentDate]]
       OR NEW.[[CommercialDocument.Mode]] IS DISTINCT FROM OLD.[[CommercialDocument.Mode]]) THEN
        IF NEW.[[CommercialDocument.Status]] <> 3 AND current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'a status change of an approved document is written at READ COMMITTED only'; END IF;
        IF EXISTS (SELECT 1 FROM [[JournalEntry.Table]] j
                    WHERE j.[[JournalEntry.SourceKey]] IN ('commdoc:' || OLD.[[CommercialDocument.Id]]::text || ':accounting:revenue', 'commdoc:' || OLD.[[CommercialDocument.Id]]::text || ':accounting:reconciliation', 'commdoc:' || OLD.[[CommercialDocument.Id]]::text || ':accounting:cogs')
                      AND j.[[JournalEntry.Status]] <> 6)
           OR EXISTS (SELECT 1 FROM [[AccountingEventRecord.Table]] a JOIN [[JournalEntry.Table]] aj ON aj.[[JournalEntry.Id]] = a.[[AccountingEventRecord.JournalEntryId]]
                       WHERE a.[[AccountingEventRecord.DocumentId]] = OLD.[[CommercialDocument.Id]] AND aj.[[JournalEntry.Status]] <> 6)
           OR EXISTS (SELECT 1 FROM {{RevenueRecognitionRecord}} r LEFT JOIN [[JournalEntry.Table]] rj ON rj.[[JournalEntry.Id]] = r.{{RevenueRecognitionRecord.JournalEntryId}}
                       WHERE r.{{RevenueRecognitionRecord.DocumentId}} = OLD.[[CommercialDocument.Id]] AND (r.{{RevenueRecognitionRecord.Outcome}} = 2 OR rj.[[JournalEntry.Status]] <> 6)) THEN
            RAISE EXCEPTION 'an approved document that has an accounting effect cannot leave the approved status or change a material field';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CommercialCancelGuard.TrGuard}} BEFORE UPDATE ON [[CommercialDocument.Table]] FOR EACH ROW EXECUTE FUNCTION {{CommercialCancelGuard.FnGuard}}();
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.revenue-recognition-record.v1:" + token).digest("hex").slice(0, 8);

function existingNames() {
  const names = new Set();
  const scan = (dir) => {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
      const p = path.join(dir, e.name);
      if (e.isDirectory()) { if (e.name !== "bin" && e.name !== "obj") scan(p); continue; }
      if (p === outSql || p === outCs) continue;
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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0053-revenue-recognition-record.cjs for the company migration of the revenue recognition and unbilled reconciliation record (S4d-6c, D-336, D-354, D-394). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// The entities name the two new tables with their columns, constraints, indexes, functions and triggers; ReconciliationLateLinkGuard names the late-link function and its trigger (attached to the document link table) and CommercialCancelGuard the cancellation function and its trigger (attached to the commercial document table).\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> RevenueRecognitionRecordMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated revenue-recognition-record schema differs from the committed files"); process.exit(1); }
  console.log("revenue-recognition-record schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
