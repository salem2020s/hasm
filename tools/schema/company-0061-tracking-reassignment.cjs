#!/usr/bin/env node
// Deterministic generator for the company migration of the TRACKING REASSIGNMENT document (Phase 3.8C slice S4b, CQ-14 (a), plan docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md S4b and OQ-7, design docs/PHASE-3.8C-DESIGN.md,
// owner decisions D-219, D-256 and D-485 (OQ-7 option (a), strictly limited); number 0061, allocated by the lead (0060 is slice S3a, PR 624); to renumber, change MIGRATION below and rename the committed SQL file; the name seed does NOT contain the number).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{TrackingReassignment.Status}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.tracking-reassignment.v1:" + token)
// (same rules as tools/schema/company-0056-tracking-ledger.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist are written [[Entity.Name]] and resolved from the
// committed generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0061-tracking-reassignment.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0061";   // company migration number (allocated by the lead); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_tracking_reassignment.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.TrackingReassignment.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map(["CompanySchema.Inventory.cs", "CompanySchema.Warehouses.cs", "CompanySchema.Fiscal.cs", "CompanySchema.LotSerialRegisters.cs", "CompanySchema.TrackingLedger.cs", "CompanySchema.ExpiryCorrection.cs", "CompanySchema.StockPosting.cs"]
  .flatMap((f) => [...parseDictionary(f)]));
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE (outside the SQL template, the generated SQL is unchanged by it): like the 0044 to 0060 functions, the trigger functions are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are
// safe only because the runtime role holds no CREATE and no TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise). They use no dynamic SQL.
// THE TWO SAFEGUARD CHANGES of this migration (owner decision D-485, OQ-7 option (a)), and nothing else: (1) the two statements "ALTER TABLE <entry table> ALTER COLUMN <PostingId | PostingLineNo> ... NOT NULL" (the migration guard has no allow path for
// them except the exact, checksum-bound entries of MigrationSafety/ApprovedNotNullDrops.cs), (2) the CREATE OR REPLACE of the ONE function of migration 0056 that guards the tracking entry table (MigrationSafety/ApprovedFunctionReplacements.cs).
const TEMPLATE = `-- Migration ${MIGRATION}: the tracking reassignment document and the second parent of tracking entries (Phase 3.8C slice S4b, CQ-14 (a), plan docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md S4b and OQ-7, owner decisions D-219, D-256 and D-485).
-- Forward-only. Three NEW tables (the document header, its lines) with structural guards, TWO NEW COLUMNS and new constraints and indexes on the tracking entry table of migration 0056, and the TWO owner-approved SAFEGUARD CHANGES of D-485 (OQ-7 option (a)), strictly limited to:
--   (A) the removal of NOT NULL from EXACTLY the two parent columns of the tracking entry table (the stock posting id and the stock posting line number), nothing else; the migration guard accepts these two statements only through the exact, checksum-bound
--       allowlist MigrationSafety/ApprovedNotNullDrops.cs (this migration, these two columns of this table), and
--   (B) the replacement (CREATE OR REPLACE) of EXACTLY ONE function of an earlier migration: the guard function of the tracking entry table created by migration 0056 (allowlist entry MigrationSafety/ApprovedFunctionReplacements.cs, bound to the checksum of this file).
-- Nothing else of any earlier migration is replaced, dropped, disabled or rewritten: the triggers, constraints, indexes and the remaining columns of the entry table stay byte-identical; no existing row is read for change or modified. Opaque physical names (D-029)
-- generated deterministically by tools/schema/company-0061-tracking-reassignment.cjs (logical dictionary: CompanySchema.TrackingReassignment.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: a QUANTITY-ONLY document that moves quantity between two LOTS of ONE item in ONE warehouse (CQ-14 (a)): no cost entry, no journal, no cost position change (D-256: no invented cost entries for relabeling). Lots only; a serial number is refused by the line guard.
-- Life cycle: 1 draft, 2 submitted, 3 POSTED (approval and posting are ONE act of an independent approver), 4 rejected, 5 cancelled. The draft can be edited (reference and reason; revision counted, last editor recorded); the lines are append-only and never edited.
-- Independence (DATABASE-enforced, not only by the service): the approver or rejecter is neither the creator, nor the last editor, nor the submitter (row check). A posted document carries its official number and fiscal year (row check) and exists only for a date in an OPEN fiscal period (the header insert and the posting transition below call the posting-availability function of
-- migration 0006, unchanged, the same function the stock period guard of migration 0034 calls, with allow_soft_closed = false: Soft Closed, Final Closed and no period are refused for every writer). The header, once decided or cancelled, never changes again and is never deleted.
--
-- THE SECOND PARENT (owner decision D-485, OQ-7): a tracking entry has EXACTLY ONE parent: a stock posting line (the existing parent) OR a line of a reassignment document, never both and never neither (row check CkParent, together with the replaced guard). The new parent columns and the old ones are
-- each both set or both null. A reassignment entry names no serial. The balances, serial states and the T1 reconciliation of migrations 0056 and 0057 keep reading the ONE entry table, unchanged.
--
-- WHAT THE REPLACED ENTRY GUARD DOES (the old behaviour for a stock posting parent is kept word for word): for a reassignment parent it requires the document to be SUBMITTED at the time of writing (entries are written inside the approver's transaction, before the document becomes posted) and the line to exist; the entry must carry the item,
-- the warehouse, the effective date and the base quantity of its line (all taken from the document, nothing is trusted from the writer), the direction OUT only for the source lot of the line and IN only for the target lot; an OUT of a lot that is EXPIRED by its EFFECTIVE expiry (the latest correction of migration 0059, otherwise the register date)
-- at the later of the document date and the writing date is refused (finding N1 of PR 197: a reassignment is never a way out for expired stock); the writing instant may not precede the submission. A unique index allows exactly one OUT and one IN entry per line; a deferred constraint trigger requires at commit that the document is POSTED and that every entry's line has its OUT and its IN
-- entry, and the posting transition requires the same for every line (immediately). Quantity is therefore never created or lost: each line moves the SAME quantity out of one lot and into another lot of the same item and warehouse, the lot balance check of migration 0056 and the tracked quantity check of migration 0057 verify the figures at commit. The serial ordering of migration 0056 is untouched (a serial entry still gets its position from the guard).
-- The runtime role holds SELECT and INSERT on the header (column-limited UPDATE for the status transitions) and SELECT and INSERT on the lines; never DELETE or TRUNCATE (grants are outside the migration, see CompanyRuntimePrivileges). NOTHING WRITES these tables unless the per-company tracking gate is ON and a document is approved: production behaviour is unchanged.

CREATE TABLE {{TrackingReassignment}} (
    {{TrackingReassignment.Id}} uuid NOT NULL,
    {{TrackingReassignment.Status}} smallint NOT NULL,
    {{TrackingReassignment.WarehouseId}} uuid NOT NULL,
    {{TrackingReassignment.DocumentDate}} date NOT NULL,
    {{TrackingReassignment.Reference}} varchar(100) NULL,
    {{TrackingReassignment.Reason}} varchar(500) NOT NULL,
    {{TrackingReassignment.Number}} varchar(60) NULL,
    {{TrackingReassignment.FiscalYearId}} uuid NULL,
    {{TrackingReassignment.Revision}} bigint NOT NULL,
    {{TrackingReassignment.CreatedBy}} uuid NOT NULL,
    {{TrackingReassignment.CreatedAtUtc}} timestamptz NOT NULL,
    {{TrackingReassignment.LastEditedBy}} uuid NOT NULL,
    {{TrackingReassignment.LastEditedAtUtc}} timestamptz NOT NULL,
    {{TrackingReassignment.SubmittedBy}} uuid NULL,
    {{TrackingReassignment.SubmittedAtUtc}} timestamptz NULL,
    {{TrackingReassignment.DecidedBy}} uuid NULL,
    {{TrackingReassignment.DecidedAtUtc}} timestamptz NULL,
    {{TrackingReassignment.DecisionNote}} varchar(500) NULL,
    {{TrackingReassignment.CancelledBy}} uuid NULL,
    {{TrackingReassignment.CancelledAtUtc}} timestamptz NULL,
    {{TrackingReassignment.CancelReason}} varchar(500) NULL,
    CONSTRAINT {{TrackingReassignment.Pk}} PRIMARY KEY ({{TrackingReassignment.Id}}),
    CONSTRAINT {{TrackingReassignment.FkWarehouse}} FOREIGN KEY ({{TrackingReassignment.WarehouseId}}) REFERENCES [[Warehouse.Table]] ([[Warehouse.Id]]),
    CONSTRAINT {{TrackingReassignment.FkYear}} FOREIGN KEY ({{TrackingReassignment.FiscalYearId}}) REFERENCES [[FiscalYear.Table]] ([[FiscalYear.Id]]),
    CONSTRAINT {{TrackingReassignment.CkValues}} CHECK ({{TrackingReassignment.Status}} IN (1, 2, 3, 4, 5) AND {{TrackingReassignment.Revision}} >= 1
        AND {{TrackingReassignment.Reason}} = btrim({{TrackingReassignment.Reason}}) AND char_length({{TrackingReassignment.Reason}}) >= 1
        AND ({{TrackingReassignment.Reference}} IS NULL OR ({{TrackingReassignment.Reference}} = btrim({{TrackingReassignment.Reference}}) AND char_length({{TrackingReassignment.Reference}}) >= 1))
        AND ({{TrackingReassignment.DecisionNote}} IS NULL OR ({{TrackingReassignment.DecisionNote}} = btrim({{TrackingReassignment.DecisionNote}}) AND char_length({{TrackingReassignment.DecisionNote}}) >= 1))
        AND ({{TrackingReassignment.CancelReason}} IS NULL OR ({{TrackingReassignment.CancelReason}} = btrim({{TrackingReassignment.CancelReason}}) AND char_length({{TrackingReassignment.CancelReason}}) >= 1))),
    CONSTRAINT {{TrackingReassignment.CkState}} CHECK (
           ({{TrackingReassignment.Status}} = 1 AND {{TrackingReassignment.SubmittedBy}} IS NULL AND {{TrackingReassignment.SubmittedAtUtc}} IS NULL AND {{TrackingReassignment.DecidedBy}} IS NULL AND {{TrackingReassignment.DecidedAtUtc}} IS NULL
               AND {{TrackingReassignment.CancelledBy}} IS NULL AND {{TrackingReassignment.CancelledAtUtc}} IS NULL AND {{TrackingReassignment.Number}} IS NULL AND {{TrackingReassignment.FiscalYearId}} IS NULL)
        OR ({{TrackingReassignment.Status}} = 2 AND {{TrackingReassignment.SubmittedBy}} IS NOT NULL AND {{TrackingReassignment.SubmittedAtUtc}} IS NOT NULL AND {{TrackingReassignment.DecidedBy}} IS NULL AND {{TrackingReassignment.DecidedAtUtc}} IS NULL
               AND {{TrackingReassignment.CancelledBy}} IS NULL AND {{TrackingReassignment.CancelledAtUtc}} IS NULL AND {{TrackingReassignment.Number}} IS NULL AND {{TrackingReassignment.FiscalYearId}} IS NULL)
        OR ({{TrackingReassignment.Status}} = 3 AND {{TrackingReassignment.SubmittedBy}} IS NOT NULL AND {{TrackingReassignment.SubmittedAtUtc}} IS NOT NULL AND {{TrackingReassignment.DecidedBy}} IS NOT NULL AND {{TrackingReassignment.DecidedAtUtc}} IS NOT NULL
               AND {{TrackingReassignment.CancelledBy}} IS NULL AND {{TrackingReassignment.CancelledAtUtc}} IS NULL AND {{TrackingReassignment.Number}} IS NOT NULL AND {{TrackingReassignment.FiscalYearId}} IS NOT NULL
               AND {{TrackingReassignment.DecidedBy}} <> {{TrackingReassignment.CreatedBy}} AND {{TrackingReassignment.DecidedBy}} <> {{TrackingReassignment.LastEditedBy}} AND {{TrackingReassignment.DecidedBy}} <> {{TrackingReassignment.SubmittedBy}})
        OR ({{TrackingReassignment.Status}} = 4 AND {{TrackingReassignment.SubmittedBy}} IS NOT NULL AND {{TrackingReassignment.SubmittedAtUtc}} IS NOT NULL AND {{TrackingReassignment.DecidedBy}} IS NOT NULL AND {{TrackingReassignment.DecidedAtUtc}} IS NOT NULL AND {{TrackingReassignment.DecisionNote}} IS NOT NULL
               AND {{TrackingReassignment.CancelledBy}} IS NULL AND {{TrackingReassignment.CancelledAtUtc}} IS NULL AND {{TrackingReassignment.Number}} IS NULL AND {{TrackingReassignment.FiscalYearId}} IS NULL
               AND {{TrackingReassignment.DecidedBy}} <> {{TrackingReassignment.CreatedBy}} AND {{TrackingReassignment.DecidedBy}} <> {{TrackingReassignment.LastEditedBy}} AND {{TrackingReassignment.DecidedBy}} <> {{TrackingReassignment.SubmittedBy}})
        OR ({{TrackingReassignment.Status}} = 5 AND {{TrackingReassignment.CancelledBy}} IS NOT NULL AND {{TrackingReassignment.CancelledAtUtc}} IS NOT NULL AND {{TrackingReassignment.CancelReason}} IS NOT NULL AND {{TrackingReassignment.DecidedBy}} IS NULL AND {{TrackingReassignment.DecidedAtUtc}} IS NULL
               AND {{TrackingReassignment.Number}} IS NULL AND {{TrackingReassignment.FiscalYearId}} IS NULL
               AND (({{TrackingReassignment.SubmittedBy}} IS NULL) = ({{TrackingReassignment.SubmittedAtUtc}} IS NULL))))
);
CREATE UNIQUE INDEX {{TrackingReassignment.UqNumber}} ON {{TrackingReassignment}} ({{TrackingReassignment.Number}}) WHERE {{TrackingReassignment.Number}} IS NOT NULL;
CREATE INDEX {{TrackingReassignment.IxStatus}} ON {{TrackingReassignment}} ({{TrackingReassignment.Status}}, {{TrackingReassignment.DocumentDate}});

CREATE TABLE {{TrackingReassignmentLine}} (
    {{TrackingReassignmentLine.ReassignmentId}} uuid NOT NULL,
    {{TrackingReassignmentLine.LineNo}} integer NOT NULL,
    {{TrackingReassignmentLine.ItemId}} uuid NOT NULL,
    {{TrackingReassignmentLine.FromLotId}} uuid NOT NULL,
    {{TrackingReassignmentLine.ToLotId}} uuid NOT NULL,
    {{TrackingReassignmentLine.BaseQuantity}} numeric(28,10) NOT NULL,
    {{TrackingReassignmentLine.CreatedAtUtc}} timestamptz NOT NULL,
    CONSTRAINT {{TrackingReassignmentLine.Pk}} PRIMARY KEY ({{TrackingReassignmentLine.ReassignmentId}}, {{TrackingReassignmentLine.LineNo}}),
    CONSTRAINT {{TrackingReassignmentLine.FkHeader}} FOREIGN KEY ({{TrackingReassignmentLine.ReassignmentId}}) REFERENCES {{TrackingReassignment}} ({{TrackingReassignment.Id}}),
    CONSTRAINT {{TrackingReassignmentLine.FkItem}} FOREIGN KEY ({{TrackingReassignmentLine.ItemId}}) REFERENCES [[Item.Table]] ([[Item.Id]]),
    CONSTRAINT {{TrackingReassignmentLine.FkFromLot}} FOREIGN KEY ({{TrackingReassignmentLine.FromLotId}}, {{TrackingReassignmentLine.ItemId}}) REFERENCES [[ItemLot.Table]] ([[ItemLot.Id]], [[ItemLot.ItemId]]),
    CONSTRAINT {{TrackingReassignmentLine.FkToLot}} FOREIGN KEY ({{TrackingReassignmentLine.ToLotId}}, {{TrackingReassignmentLine.ItemId}}) REFERENCES [[ItemLot.Table]] ([[ItemLot.Id]], [[ItemLot.ItemId]]),
    CONSTRAINT {{TrackingReassignmentLine.CkValues}} CHECK ({{TrackingReassignmentLine.LineNo}} > 0 AND {{TrackingReassignmentLine.BaseQuantity}} > 0 AND {{TrackingReassignmentLine.FromLotId}} <> {{TrackingReassignmentLine.ToLotId}})
);

CREATE FUNCTION {{TrackingReassignment.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'tracking reassignments are never emptied as a whole'; END IF;
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'a tracking reassignment is never deleted'; END IF;
    IF TG_OP = 'INSERT' THEN
        IF NEW.{{TrackingReassignment.Status}} <> 1 OR NEW.{{TrackingReassignment.Revision}} <> 1 OR NEW.{{TrackingReassignment.LastEditedBy}} <> NEW.{{TrackingReassignment.CreatedBy}} THEN
            RAISE EXCEPTION 'a tracking reassignment starts as a draft, revision 1, last edited by its creator';
        END IF;
        PERFORM [[FiscalCalendar.PostableFunction]](NEW.{{TrackingReassignment.DocumentDate}}, false);
        RETURN NEW;
    END IF;
    IF NEW.{{TrackingReassignment.Id}} <> OLD.{{TrackingReassignment.Id}} OR NEW.{{TrackingReassignment.WarehouseId}} <> OLD.{{TrackingReassignment.WarehouseId}} OR NEW.{{TrackingReassignment.DocumentDate}} <> OLD.{{TrackingReassignment.DocumentDate}}
       OR NEW.{{TrackingReassignment.CreatedBy}} <> OLD.{{TrackingReassignment.CreatedBy}} OR NEW.{{TrackingReassignment.CreatedAtUtc}} <> OLD.{{TrackingReassignment.CreatedAtUtc}} THEN
        RAISE EXCEPTION 'the identity, warehouse, date and creator of a tracking reassignment never change';
    END IF;
    IF OLD.{{TrackingReassignment.Status}} IN (3, 4, 5) THEN RAISE EXCEPTION 'a posted, rejected or cancelled tracking reassignment never changes'; END IF;
    IF OLD.{{TrackingReassignment.Status}} = 1 AND NEW.{{TrackingReassignment.Status}} = 1 THEN
        IF NEW.{{TrackingReassignment.Revision}} <> OLD.{{TrackingReassignment.Revision}} + 1 THEN RAISE EXCEPTION 'a draft edit is a counted revision'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.{{TrackingReassignment.Revision}} <> OLD.{{TrackingReassignment.Revision}} OR NEW.{{TrackingReassignment.Reference}} IS DISTINCT FROM OLD.{{TrackingReassignment.Reference}} OR NEW.{{TrackingReassignment.Reason}} <> OLD.{{TrackingReassignment.Reason}}
       OR NEW.{{TrackingReassignment.LastEditedBy}} <> OLD.{{TrackingReassignment.LastEditedBy}} OR NEW.{{TrackingReassignment.LastEditedAtUtc}} <> OLD.{{TrackingReassignment.LastEditedAtUtc}} THEN
        RAISE EXCEPTION 'only a draft edit changes the reference, the reason and the last editor';
    END IF;
    IF OLD.{{TrackingReassignment.Status}} = 2 AND (NEW.{{TrackingReassignment.SubmittedBy}} IS DISTINCT FROM OLD.{{TrackingReassignment.SubmittedBy}} OR NEW.{{TrackingReassignment.SubmittedAtUtc}} IS DISTINCT FROM OLD.{{TrackingReassignment.SubmittedAtUtc}}) THEN
        RAISE EXCEPTION 'the submitter of a tracking reassignment never changes';
    END IF;
    IF OLD.{{TrackingReassignment.Status}} = 1 AND NEW.{{TrackingReassignment.Status}} = 2 THEN
        IF NOT EXISTS (SELECT 1 FROM {{TrackingReassignmentLine}} l WHERE l.{{TrackingReassignmentLine.ReassignmentId}} = NEW.{{TrackingReassignment.Id}}) THEN RAISE EXCEPTION 'a tracking reassignment needs at least one line'; END IF;
    ELSIF OLD.{{TrackingReassignment.Status}} = 2 AND NEW.{{TrackingReassignment.Status}} = 3 THEN
        PERFORM [[FiscalCalendar.PostableFunction]](NEW.{{TrackingReassignment.DocumentDate}}, false);
        IF EXISTS (SELECT 1 FROM {{TrackingReassignmentLine}} l WHERE l.{{TrackingReassignmentLine.ReassignmentId}} = NEW.{{TrackingReassignment.Id}}
                    AND ((SELECT count(*) FROM [[ItemTrackingEntry.Table]] e WHERE e.{{ItemTrackingEntryParent.ReassignmentId}} = l.{{TrackingReassignmentLine.ReassignmentId}} AND e.{{ItemTrackingEntryParent.ReassignmentLineNo}} = l.{{TrackingReassignmentLine.LineNo}} AND e.[[ItemTrackingEntry.Direction]] = 2) <> 1
                         OR (SELECT count(*) FROM [[ItemTrackingEntry.Table]] e WHERE e.{{ItemTrackingEntryParent.ReassignmentId}} = l.{{TrackingReassignmentLine.ReassignmentId}} AND e.{{ItemTrackingEntryParent.ReassignmentLineNo}} = l.{{TrackingReassignmentLine.LineNo}} AND e.[[ItemTrackingEntry.Direction]] = 1) <> 1)) THEN
            RAISE EXCEPTION 'a posted tracking reassignment has exactly one out and one in entry per line';
        END IF;
        IF NOT EXISTS (SELECT 1 FROM {{TrackingReassignmentLine}} l WHERE l.{{TrackingReassignmentLine.ReassignmentId}} = NEW.{{TrackingReassignment.Id}}) THEN RAISE EXCEPTION 'a tracking reassignment needs at least one line'; END IF;
    ELSIF (OLD.{{TrackingReassignment.Status}} = 2 AND NEW.{{TrackingReassignment.Status}} IN (4, 5)) OR (OLD.{{TrackingReassignment.Status}} = 1 AND NEW.{{TrackingReassignment.Status}} = 5) THEN
        IF EXISTS (SELECT 1 FROM [[ItemTrackingEntry.Table]] e WHERE e.{{ItemTrackingEntryParent.ReassignmentId}} = NEW.{{TrackingReassignment.Id}}) THEN RAISE EXCEPTION 'a tracking reassignment with entries is posted, never rejected or cancelled'; END IF;
    ELSE
        RAISE EXCEPTION 'this change of state of a tracking reassignment is not allowed';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{TrackingReassignment.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{TrackingReassignment}} FOR EACH ROW EXECUTE FUNCTION {{TrackingReassignment.FnGuard}}();
CREATE TRIGGER {{TrackingReassignment.TrTruncate}} BEFORE TRUNCATE ON {{TrackingReassignment}} FOR EACH STATEMENT EXECUTE FUNCTION {{TrackingReassignment.FnGuard}}();

CREATE FUNCTION {{TrackingReassignmentLine.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    st smallint;
    islot boolean;
    isexp boolean;
    isserial boolean;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the lines of tracking reassignments are never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'the lines of a tracking reassignment are append-only'; END IF;
    SELECT h.{{TrackingReassignment.Status}} INTO st FROM {{TrackingReassignment}} h WHERE h.{{TrackingReassignment.Id}} = NEW.{{TrackingReassignmentLine.ReassignmentId}} FOR SHARE;
    IF st IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'the lines of a tracking reassignment are written while it is a draft'; END IF;
    SELECT i.[[Item.IsLot]], i.[[Item.HasExpiry]], i.[[Item.IsSerial]] INTO islot, isexp, isserial FROM [[Item.Table]] i WHERE i.[[Item.Id]] = NEW.{{TrackingReassignmentLine.ItemId}};
    IF NOT (COALESCE(islot, false) OR COALESCE(isexp, false)) THEN RAISE EXCEPTION 'a tracking reassignment moves quantity between lots of a lot or expiry item'; END IF;
    IF COALESCE(isserial, false) THEN RAISE EXCEPTION 'a tracking reassignment does not move items with the serial flag'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{TrackingReassignmentLine.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{TrackingReassignmentLine}} FOR EACH ROW EXECUTE FUNCTION {{TrackingReassignmentLine.FnGuard}}();
CREATE TRIGGER {{TrackingReassignmentLine.TrTruncate}} BEFORE TRUNCATE ON {{TrackingReassignmentLine}} FOR EACH STATEMENT EXECUTE FUNCTION {{TrackingReassignmentLine.FnGuard}}();

-- SAFEGUARD CHANGE (A), owner decision D-485: the two parent columns of the tracking entry table become nullable, and nothing else is relaxed.
ALTER TABLE [[ItemTrackingEntry.Table]] ALTER COLUMN [[ItemTrackingEntry.PostingId]] DROP NOT NULL;
ALTER TABLE [[ItemTrackingEntry.Table]] ALTER COLUMN [[ItemTrackingEntry.PostingLineNo]] DROP NOT NULL;

ALTER TABLE [[ItemTrackingEntry.Table]] ADD COLUMN {{ItemTrackingEntryParent.ReassignmentId}} uuid NULL;
ALTER TABLE [[ItemTrackingEntry.Table]] ADD COLUMN {{ItemTrackingEntryParent.ReassignmentLineNo}} integer NULL;
ALTER TABLE [[ItemTrackingEntry.Table]] ADD CONSTRAINT {{ItemTrackingEntryParent.FkReassignmentLine}} FOREIGN KEY ({{ItemTrackingEntryParent.ReassignmentId}}, {{ItemTrackingEntryParent.ReassignmentLineNo}}) REFERENCES {{TrackingReassignmentLine}} ({{TrackingReassignmentLine.ReassignmentId}}, {{TrackingReassignmentLine.LineNo}});
-- EXACTLY ONE VALID PARENT (T12): the posting parent columns are both set or both null, the reassignment parent columns likewise, and exactly one of the two parents is set; a reassignment entry names no serial.
ALTER TABLE [[ItemTrackingEntry.Table]] ADD CONSTRAINT {{ItemTrackingEntryParent.CkParent}} CHECK (
    (([[ItemTrackingEntry.PostingId]] IS NOT NULL) = ([[ItemTrackingEntry.PostingLineNo]] IS NOT NULL))
    AND (({{ItemTrackingEntryParent.ReassignmentId}} IS NOT NULL) = ({{ItemTrackingEntryParent.ReassignmentLineNo}} IS NOT NULL))
    AND num_nonnulls([[ItemTrackingEntry.PostingId]], {{ItemTrackingEntryParent.ReassignmentId}}) = 1
    AND ({{ItemTrackingEntryParent.ReassignmentId}} IS NULL OR [[ItemTrackingEntry.SerialId]] IS NULL));
CREATE UNIQUE INDEX {{ItemTrackingEntryParent.UqReassignmentDirection}} ON [[ItemTrackingEntry.Table]] ({{ItemTrackingEntryParent.ReassignmentId}}, {{ItemTrackingEntryParent.ReassignmentLineNo}}, [[ItemTrackingEntry.Direction]]) WHERE {{ItemTrackingEntryParent.ReassignmentId}} IS NOT NULL;

-- SAFEGUARD CHANGE (B), owner decision D-485: the guard function of the tracking entry table (created by migration 0056) is replaced. For a stock posting parent it is the old function word for word.
CREATE OR REPLACE FUNCTION [[ItemTrackingEntry.FnGuard]]() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    line_item uuid;
    serial_item uuid;
    last_dir smallint;
    last_wh uuid;
    seq_no integer;
    h_status smallint;
    h_wh uuid;
    h_date date;
    h_submitted timestamptz;
    l_item uuid;
    l_from uuid;
    l_to uuid;
    l_qty numeric;
    lot_exp date;
    operative date;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the tracking ledger is never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'tracking ledger entries are append-only'; END IF;
    IF num_nonnulls(NEW.[[ItemTrackingEntry.PostingId]], NEW.{{ItemTrackingEntryParent.ReassignmentId}}) <> 1 THEN RAISE EXCEPTION 'a tracking entry has exactly one parent'; END IF;
    IF NEW.[[ItemTrackingEntry.PostingId]] IS NOT NULL THEN
        SELECT l.[[StockPostingLine.ItemId]] INTO line_item FROM [[StockPostingLine.Table]] l WHERE l.[[StockPostingLine.PostingId]] = NEW.[[ItemTrackingEntry.PostingId]] AND l.[[StockPostingLine.LineNo]] = NEW.[[ItemTrackingEntry.PostingLineNo]];
        IF line_item IS DISTINCT FROM NEW.[[ItemTrackingEntry.ItemId]] THEN RAISE EXCEPTION 'a tracking entry names the item of its stock posting line'; END IF;
    ELSE
        IF NEW.[[ItemTrackingEntry.SerialId]] IS NOT NULL THEN RAISE EXCEPTION 'a tracking reassignment moves lots only'; END IF;
        SELECT h.{{TrackingReassignment.Status}}, h.{{TrackingReassignment.WarehouseId}}, h.{{TrackingReassignment.DocumentDate}}, h.{{TrackingReassignment.SubmittedAtUtc}} INTO h_status, h_wh, h_date, h_submitted
            FROM {{TrackingReassignment}} h WHERE h.{{TrackingReassignment.Id}} = NEW.{{ItemTrackingEntryParent.ReassignmentId}} FOR SHARE;
        IF h_status IS DISTINCT FROM 2 THEN RAISE EXCEPTION 'tracking reassignment entries are written only while the reassignment awaits its decision'; END IF;
        SELECT l.{{TrackingReassignmentLine.ItemId}}, l.{{TrackingReassignmentLine.FromLotId}}, l.{{TrackingReassignmentLine.ToLotId}}, l.{{TrackingReassignmentLine.BaseQuantity}} INTO l_item, l_from, l_to, l_qty
            FROM {{TrackingReassignmentLine}} l WHERE l.{{TrackingReassignmentLine.ReassignmentId}} = NEW.{{ItemTrackingEntryParent.ReassignmentId}} AND l.{{TrackingReassignmentLine.LineNo}} = NEW.{{ItemTrackingEntryParent.ReassignmentLineNo}};
        IF NOT FOUND THEN RAISE EXCEPTION 'a tracking entry names an existing reassignment line'; END IF;
        IF NEW.[[ItemTrackingEntry.ItemId]] <> l_item OR NEW.[[ItemTrackingEntry.WarehouseId]] <> h_wh OR NEW.[[ItemTrackingEntry.EffectiveDate]] <> h_date OR NEW.[[ItemTrackingEntry.BaseQuantity]] <> l_qty THEN
            RAISE EXCEPTION 'a tracking entry of a reassignment carries the item, warehouse, date and quantity of its line';
        END IF;
        IF NOT ((NEW.[[ItemTrackingEntry.Direction]] = 2 AND NEW.[[ItemTrackingEntry.LotId]] = l_from) OR (NEW.[[ItemTrackingEntry.Direction]] = 1 AND NEW.[[ItemTrackingEntry.LotId]] = l_to)) THEN
            RAISE EXCEPTION 'a tracking entry of a reassignment moves out of the source lot and into the target lot of its line';
        END IF;
        IF NEW.[[ItemTrackingEntry.CreatedAtUtc]] < h_submitted THEN RAISE EXCEPTION 'a tracking reassignment entry cannot precede the submission'; END IF;
        PERFORM [[FiscalCalendar.PostableFunction]](h_date, false);
        IF NEW.[[ItemTrackingEntry.Direction]] = 2 THEN
            SELECT COALESCE((SELECT x.[[ItemExpiryCorrection.NewExpiresOn]] FROM [[ItemExpiryCorrection.Table]] x WHERE x.[[ItemExpiryCorrection.LotId]] = l_from ORDER BY x.[[ItemExpiryCorrection.Seq]] DESC LIMIT 1), lt.[[ItemLot.ExpiresOn]]) INTO lot_exp
                FROM [[ItemLot.Table]] lt WHERE lt.[[ItemLot.Id]] = l_from;
            operative := GREATEST(h_date, (NEW.[[ItemTrackingEntry.CreatedAtUtc]] AT TIME ZONE 'UTC')::date);
            IF lot_exp IS NOT NULL AND operative >= lot_exp THEN RAISE EXCEPTION 'lot_expired'; END IF;
        END IF;
    END IF;
    IF NEW.[[ItemTrackingEntry.SerialId]] IS NOT NULL THEN
        SELECT s.[[ItemSerial.ItemId]] INTO serial_item FROM [[ItemSerial.Table]] s WHERE s.[[ItemSerial.Id]] = NEW.[[ItemTrackingEntry.SerialId]] FOR UPDATE;
        IF serial_item IS DISTINCT FROM NEW.[[ItemTrackingEntry.ItemId]] THEN RAISE EXCEPTION 'a serial entry names the item of its serial number'; END IF;
        SELECT count(*) INTO seq_no FROM [[ItemTrackingEntry.Table]] c WHERE c.[[ItemTrackingEntry.SerialId]] = NEW.[[ItemTrackingEntry.SerialId]];
        NEW.[[ItemTrackingEntry.SerialSeq]] := seq_no + 1;
        SELECT e.[[ItemTrackingEntry.Direction]], e.[[ItemTrackingEntry.WarehouseId]] INTO last_dir, last_wh FROM [[ItemTrackingEntry.Table]] e WHERE e.[[ItemTrackingEntry.SerialId]] = NEW.[[ItemTrackingEntry.SerialId]] ORDER BY e.[[ItemTrackingEntry.SerialSeq]] DESC LIMIT 1;
        IF NEW.[[ItemTrackingEntry.Direction]] = 1 AND last_dir = 1 THEN RAISE EXCEPTION 'a serial number is in stock in one warehouse only'; END IF;
        IF NEW.[[ItemTrackingEntry.Direction]] = 2 AND (last_dir IS DISTINCT FROM 1 OR last_wh <> NEW.[[ItemTrackingEntry.WarehouseId]]) THEN RAISE EXCEPTION 'a serial number leaves only the warehouse it is in'; END IF;
    END IF;
    RETURN NEW;
END;
$$;

-- Commit-time agreement of a reassignment entry with its document: the document is POSTED and the line of the entry has exactly one OUT and one IN entry (a lone entry, or entries of a document that is not posted, abort the commit).
CREATE FUNCTION {{ItemTrackingEntryParent.FnCheck}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    st smallint;
    ins bigint;
    outs bigint;
BEGIN
    SELECT h.{{TrackingReassignment.Status}} INTO st FROM {{TrackingReassignment}} h WHERE h.{{TrackingReassignment.Id}} = NEW.{{ItemTrackingEntryParent.ReassignmentId}};
    IF st IS DISTINCT FROM 3 THEN RAISE EXCEPTION 'a tracking reassignment entry exists only for a posted reassignment'; END IF;
    SELECT count(*) FILTER (WHERE e.[[ItemTrackingEntry.Direction]] = 1), count(*) FILTER (WHERE e.[[ItemTrackingEntry.Direction]] = 2) INTO ins, outs FROM [[ItemTrackingEntry.Table]] e
        WHERE e.{{ItemTrackingEntryParent.ReassignmentId}} = NEW.{{ItemTrackingEntryParent.ReassignmentId}} AND e.{{ItemTrackingEntryParent.ReassignmentLineNo}} = NEW.{{ItemTrackingEntryParent.ReassignmentLineNo}};
    IF ins <> 1 OR outs <> 1 THEN RAISE EXCEPTION 'a reassignment line has exactly one out entry and one in entry'; END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{ItemTrackingEntryParent.TrCheck}} AFTER INSERT ON [[ItemTrackingEntry.Table]] DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.{{ItemTrackingEntryParent.ReassignmentId}} IS NOT NULL) EXECUTE FUNCTION {{ItemTrackingEntryParent.FnCheck}}();

REVOKE ALL ON TABLE {{TrackingReassignment}} FROM PUBLIC;
REVOKE ALL ON TABLE {{TrackingReassignmentLine}} FROM PUBLIC;
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.tracking-reassignment.v1:" + token).digest("hex").slice(0, 8);

// Collision scan: every physical name used by an EARLIER migration (the numbered SQL files of both databases). Migrations of the same or a later number are NOT scanned (they may legitimately reference the names this
// migration creates, and scanning them would break a merged generator's --check).
function existingNames() {
  const names = new Set();
  const scan = (dir, company) => {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
      const p = path.join(dir, e.name);
      if (e.isDirectory()) { if (e.name !== "bin" && e.name !== "obj") scan(p, company); continue; }
      if (p === outSql || !/\.sql$/.test(e.name)) continue;
      const num = /^(\d{4})_/.exec(e.name);
      if (company && num && num[1] >= MIGRATION) continue;
      for (const m of fs.readFileSync(p, "utf8").matchAll(/\b[tcfkr]_[0-9a-f]{8}\b/g)) names.add(m[0]);
    }
  };
  scan(path.join(infra, "CompanyDatabase"), true); scan(path.join(infra, "SystemDatabase"), false);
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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0061-tracking-reassignment.cjs for the company migration of the tracking reassignment document (Phase 3.8C slice S4b, CQ-14 (a), D-485). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// TrackingReassignment and TrackingReassignmentLine name the new tables with their columns, constraints, indexes, functions and triggers; ItemTrackingEntryParent names the NEW columns, constraints, index, function and trigger that migration 0061 adds to the tracking entry table of migration 0056.\n" +
    "public static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> TrackingReassignmentMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated tracking-reassignment schema differs from the committed files"); process.exit(1); }
  console.log("tracking-reassignment schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
