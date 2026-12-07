#!/usr/bin/env node
// Deterministic generator for the company migration of the tracking ledger and its activation gate state (Phase 3.8C slice S2a, design docs/PHASE-3.8C-DESIGN.md 5.2, 6 and 11 (T1, T2, T4), implementation plan docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md S2a and section 3 rule 4,
// owner decisions D-219 and D-256; number 0056, allocated by merge order; to renumber, change MIGRATION below and rename the committed SQL file; the name seed does NOT contain the number, so a renumbering touches nothing else).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{ItemTrackingEntry.PostingId}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.tracking-ledger.v1:" + token)
// (same rules as tools/schema/company-0054-lot-serial-registers.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist (migrations 0005, 0012, 0013, 0016, 0054 and others)
// are written [[Entity.Name]] and resolved from the committed generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0056-tracking-ledger.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0056";   // company migration number (merge order); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_tracking_ledger.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.TrackingLedger.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map(["CompanySchema.Inventory.cs", "CompanySchema.Warehouses.cs", "CompanySchema.StockDocuments.cs", "CompanySchema.StockPosting.cs", "CompanySchema.LotSerialRegisters.cs"].flatMap((f) => [...parseDictionary(f)]));
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE: like the 0044 to 0055 functions, the trigger functions of the template are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds
// no CREATE and no TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise). They use no dynamic SQL. The ONE function that is meant to be called (the gate writer) is also not SECURITY DEFINER (the migration guard refuses it): it runs with the
// privileges of whoever calls it, no grant code names it, and the runtime role holds no UPDATE privilege on the gate table it changes. This comment is outside the SQL template: the generated SQL is unchanged by it.
const TEMPLATE = `-- Migration ${MIGRATION}: the tracking ledger and the per-company activation gate state (Phase 3.8C slice S2a, design docs/PHASE-3.8C-DESIGN.md sections 5.2, 6 and 11 (T1, T2, T4), plan docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md S2a and section 3 rule 4, owner decisions D-219 and D-256).
-- Forward-only and ADDITIVE: FOUR new tables with their structural guards, new functions, new triggers on the new tables, and TWO new triggers (and ONE new function) on the serial register of migration 0054 (a table created by slice S1b; its own function and triggers
-- stay untouched). No existing function, trigger, constraint, table or row is replaced, dropped, read for change or modified; the single row inserted is the OFF state of the new gate table. NOTHING WRITES the tracking tables yet: the posting of tracked items stays
-- refused by the services (tracked_item_not_supported_yet) until slice S2c, so production behaviour is unchanged. Opaque physical names (D-029) generated deterministically by tools/schema/company-0056-tracking-ledger.cjs
-- (logical dictionary: CompanySchema.TrackingLedger.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (1): the ACTIVATION GATE STATE (plan section 3 rule 4): exactly one row per company, OFF by default. The row is meant to change ONLY through the guarded function below; the row trigger keeps every change (also one made directly by the table owner, the only role with UPDATE) a counted and dated revision and the row
-- permanent, and, because the migration guard refuses set_config and SECURITY DEFINER, the TABLE PRIVILEGE is the barrier against every other role: the grant code gives the runtime role SELECT on the table and nothing else (a function is executable by PUBLIC by default, but it runs with the caller's privileges and the runtime role holds no UPDATE on the table, so a call by it fails; an ACL on the function would not survive a restore, which dumps no privileges, and would differ in the restore catalog test), there is no endpoint or screen, and nothing in production code calls it.
-- Activation (its audited action and its fail-closed checks) is slice S2f; the test-only helper that turns the gate ON lives in the test assembly. The row is never inserted again, deleted or truncated.
--
-- WHAT THIS IS (2): DOCUMENT LINE TRACKING: the lots (a lot code with a base quantity) or serial numbers (quantity one) named on a stock document line, for a revision of the document. They are written only while the document is a draft and are
-- append-only: an edit of the document writes the rows of its new revision (the old rows stay as history). No foreign key to the document line (a draft edit replaces its lines): the guard checks that the line exists and carries the item.
--
-- WHAT THIS IS (3): the TRACKING ENTRY LEDGER, append-only (T4): one row per lot or serial movement, with the stock posting line as its single parent (a second parent arrives with slice S4b), the direction (1 in, 2 out), the base quantity
-- (serial: one), the warehouse and the effective date. An entry of a serial is refused when it would put the serial in stock twice or take it out of a warehouse it is not in.
--
-- ORDER OF A SERIAL'S ENTRIES: the guard (under the serial row lock) assigns each serial entry its position SerialSeq = the number of entries the serial already has plus one, whatever the caller supplied; the serial rules read the "latest" entry by that position, never by the identity id (a role with INSERT can choose an id with OVERRIDING SYSTEM VALUE). Unique per serial.
--
-- WHAT THIS IS (4): the TRACKING BALANCE per item, warehouse and lot, never negative (T2); it can only equal the sum of its entries: a deferred check at commit compares the balance with its entries from both sides (a changed balance with no
-- entry and an entry with no matching balance both abort), so a balance changes only together with an entry. The state and warehouse of a serial row (migration 0054; the only columns the runtime role may UPDATE) follow its latest entry the same way.
-- The runtime role holds SELECT and INSERT on the entry, balance and line tables (and column-limited UPDATE on the balance quantity and the serial state), never DELETE or TRUNCATE (grants are outside the migration, see CompanyRuntimePrivileges).

CREATE TABLE {{TrackingGate}} (
    {{TrackingGate.Id}} smallint NOT NULL,
    {{TrackingGate.Active}} boolean NOT NULL DEFAULT false,
    {{TrackingGate.Revision}} bigint NOT NULL DEFAULT 0,
    {{TrackingGate.ChangedAtUtc}} timestamptz NULL,
    CONSTRAINT {{TrackingGate.Pk}} PRIMARY KEY ({{TrackingGate.Id}}),
    CONSTRAINT {{TrackingGate.CkSingle}} CHECK ({{TrackingGate.Id}} = 1)
);
INSERT INTO {{TrackingGate}} ({{TrackingGate.Id}}, {{TrackingGate.Active}}) VALUES (1, false);

CREATE FUNCTION {{TrackingGate.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the tracking gate state is never emptied'; END IF;
    IF TG_OP <> 'UPDATE' THEN RAISE EXCEPTION 'the tracking gate state row is permanent'; END IF;
    IF NEW.{{TrackingGate.Id}} <> OLD.{{TrackingGate.Id}} THEN RAISE EXCEPTION 'the tracking gate state row is permanent'; END IF;
    IF NEW.{{TrackingGate.Revision}} <> OLD.{{TrackingGate.Revision}} + 1 OR NEW.{{TrackingGate.ChangedAtUtc}} IS NULL THEN RAISE EXCEPTION 'the tracking gate state changes only as a counted and dated revision'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{TrackingGate.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{TrackingGate}} FOR EACH ROW EXECUTE FUNCTION {{TrackingGate.FnGuard}}();
CREATE TRIGGER {{TrackingGate.TrTruncate}} BEFORE TRUNCATE ON {{TrackingGate}} FOR EACH STATEMENT EXECUTE FUNCTION {{TrackingGate.FnGuard}}();

CREATE FUNCTION {{TrackingGate.FnSet}}(p_active boolean) RETURNS boolean LANGUAGE plpgsql AS $$
BEGIN
    UPDATE {{TrackingGate}} SET {{TrackingGate.Active}} = p_active, {{TrackingGate.Revision}} = {{TrackingGate.Revision}} + 1, {{TrackingGate.ChangedAtUtc}} = now() WHERE {{TrackingGate.Id}} = 1;
    RETURN p_active;
END;
$$;

CREATE TABLE {{ItemTrackingLine}} (
    {{ItemTrackingLine.Id}} uuid NOT NULL,
    {{ItemTrackingLine.DocumentId}} uuid NOT NULL,
    {{ItemTrackingLine.LineNo}} integer NOT NULL,
    {{ItemTrackingLine.DocumentRevision}} bigint NOT NULL,
    {{ItemTrackingLine.ItemId}} uuid NOT NULL,
    {{ItemTrackingLine.LotCode}} varchar(50) NULL,
    {{ItemTrackingLine.SerialNo}} varchar(100) NULL,
    {{ItemTrackingLine.ManufacturedOn}} date NULL,
    {{ItemTrackingLine.ExpiresOn}} date NULL,
    {{ItemTrackingLine.BaseQuantity}} numeric(28,10) NOT NULL,
    {{ItemTrackingLine.CreatedAtUtc}} timestamptz NOT NULL,
    CONSTRAINT {{ItemTrackingLine.Pk}} PRIMARY KEY ({{ItemTrackingLine.Id}}),
    CONSTRAINT {{ItemTrackingLine.FkDocument}} FOREIGN KEY ({{ItemTrackingLine.DocumentId}}) REFERENCES [[StockDocument.Table]] ([[StockDocument.Id]]),
    CONSTRAINT {{ItemTrackingLine.FkItem}} FOREIGN KEY ({{ItemTrackingLine.ItemId}}) REFERENCES [[Item.Table]] ([[Item.Id]]),
    CONSTRAINT {{ItemTrackingLine.CkValues}} CHECK ({{ItemTrackingLine.LineNo}} > 0 AND {{ItemTrackingLine.DocumentRevision}} > 0 AND {{ItemTrackingLine.BaseQuantity}} > 0
        AND num_nonnulls({{ItemTrackingLine.LotCode}}, {{ItemTrackingLine.SerialNo}}) = 1
        AND ({{ItemTrackingLine.LotCode}} IS NULL OR ({{ItemTrackingLine.LotCode}} = upper(btrim({{ItemTrackingLine.LotCode}})) AND char_length({{ItemTrackingLine.LotCode}}) >= 1))
        AND ({{ItemTrackingLine.SerialNo}} IS NULL OR ({{ItemTrackingLine.SerialNo}} = upper(btrim({{ItemTrackingLine.SerialNo}})) AND char_length({{ItemTrackingLine.SerialNo}}) >= 1
             AND {{ItemTrackingLine.BaseQuantity}} = 1 AND {{ItemTrackingLine.ManufacturedOn}} IS NULL))
        AND ({{ItemTrackingLine.ManufacturedOn}} IS NULL OR {{ItemTrackingLine.ExpiresOn}} IS NULL OR {{ItemTrackingLine.ManufacturedOn}} <= {{ItemTrackingLine.ExpiresOn}}))
);
CREATE UNIQUE INDEX {{ItemTrackingLine.UqLot}} ON {{ItemTrackingLine}} ({{ItemTrackingLine.DocumentId}}, {{ItemTrackingLine.LineNo}}, {{ItemTrackingLine.DocumentRevision}}, {{ItemTrackingLine.LotCode}}) WHERE {{ItemTrackingLine.LotCode}} IS NOT NULL;
CREATE UNIQUE INDEX {{ItemTrackingLine.UqSerial}} ON {{ItemTrackingLine}} ({{ItemTrackingLine.DocumentId}}, {{ItemTrackingLine.DocumentRevision}}, {{ItemTrackingLine.ItemId}}, {{ItemTrackingLine.SerialNo}}) WHERE {{ItemTrackingLine.SerialNo}} IS NOT NULL;
CREATE INDEX {{ItemTrackingLine.IxLine}} ON {{ItemTrackingLine}} ({{ItemTrackingLine.DocumentId}}, {{ItemTrackingLine.DocumentRevision}}, {{ItemTrackingLine.LineNo}});

CREATE FUNCTION {{ItemTrackingLine.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    st smallint;
    line_item uuid;
    islot boolean;
    isserial boolean;
    isexp boolean;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the tracking details of document lines are never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'the tracking details of a document revision are append-only'; END IF;
    SELECT d.[[StockDocument.Status]] INTO st FROM [[StockDocument.Table]] d WHERE d.[[StockDocument.Id]] = NEW.{{ItemTrackingLine.DocumentId}};
    IF st IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'tracking details are written only while the stock document is a draft'; END IF;
    SELECT l.[[StockDocumentLine.ItemId]] INTO line_item FROM [[StockDocumentLine.Table]] l WHERE l.[[StockDocumentLine.DocumentId]] = NEW.{{ItemTrackingLine.DocumentId}} AND l.[[StockDocumentLine.LineNo]] = NEW.{{ItemTrackingLine.LineNo}};
    IF line_item IS DISTINCT FROM NEW.{{ItemTrackingLine.ItemId}} THEN RAISE EXCEPTION 'tracking details name the item of their document line'; END IF;
    SELECT i.[[Item.IsLot]], i.[[Item.IsSerial]], i.[[Item.HasExpiry]] INTO islot, isserial, isexp FROM [[Item.Table]] i WHERE i.[[Item.Id]] = NEW.{{ItemTrackingLine.ItemId}};
    IF NEW.{{ItemTrackingLine.LotCode}} IS NOT NULL AND NOT (COALESCE(islot, false) OR COALESCE(isexp, false)) THEN RAISE EXCEPTION 'a lot detail belongs to an item with the lot or the expiry flag'; END IF;
    IF NEW.{{ItemTrackingLine.SerialNo}} IS NOT NULL AND NOT COALESCE(isserial, false) THEN RAISE EXCEPTION 'a serial detail belongs to an item with the serial flag'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{ItemTrackingLine.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{ItemTrackingLine}} FOR EACH ROW EXECUTE FUNCTION {{ItemTrackingLine.FnGuard}}();
CREATE TRIGGER {{ItemTrackingLine.TrTruncate}} BEFORE TRUNCATE ON {{ItemTrackingLine}} FOR EACH STATEMENT EXECUTE FUNCTION {{ItemTrackingLine.FnGuard}}();

CREATE TABLE {{ItemTrackingEntry}} (
    {{ItemTrackingEntry.Id}} bigint GENERATED ALWAYS AS IDENTITY NOT NULL,
    {{ItemTrackingEntry.PostingId}} uuid NOT NULL,
    {{ItemTrackingEntry.PostingLineNo}} integer NOT NULL,
    {{ItemTrackingEntry.ItemId}} uuid NOT NULL,
    {{ItemTrackingEntry.WarehouseId}} uuid NOT NULL,
    {{ItemTrackingEntry.LotId}} uuid NULL,
    {{ItemTrackingEntry.SerialId}} uuid NULL,
    {{ItemTrackingEntry.SerialSeq}} integer NULL,
    {{ItemTrackingEntry.Direction}} smallint NOT NULL,
    {{ItemTrackingEntry.BaseQuantity}} numeric(28,10) NOT NULL,
    {{ItemTrackingEntry.EffectiveDate}} date NOT NULL,
    {{ItemTrackingEntry.CreatedAtUtc}} timestamptz NOT NULL,
    CONSTRAINT {{ItemTrackingEntry.Pk}} PRIMARY KEY ({{ItemTrackingEntry.Id}}),
    CONSTRAINT {{ItemTrackingEntry.FkPostingLine}} FOREIGN KEY ({{ItemTrackingEntry.PostingId}}, {{ItemTrackingEntry.PostingLineNo}}) REFERENCES [[StockPostingLine.Table]] ([[StockPostingLine.PostingId]], [[StockPostingLine.LineNo]]),
    CONSTRAINT {{ItemTrackingEntry.FkItem}} FOREIGN KEY ({{ItemTrackingEntry.ItemId}}) REFERENCES [[Item.Table]] ([[Item.Id]]),
    CONSTRAINT {{ItemTrackingEntry.FkWarehouse}} FOREIGN KEY ({{ItemTrackingEntry.WarehouseId}}) REFERENCES [[Warehouse.Table]] ([[Warehouse.Id]]),
    CONSTRAINT {{ItemTrackingEntry.FkLot}} FOREIGN KEY ({{ItemTrackingEntry.LotId}}, {{ItemTrackingEntry.ItemId}}) REFERENCES [[ItemLot.Table]] ([[ItemLot.Id]], [[ItemLot.ItemId]]),
    CONSTRAINT {{ItemTrackingEntry.FkSerial}} FOREIGN KEY ({{ItemTrackingEntry.SerialId}}) REFERENCES [[ItemSerial.Table]] ([[ItemSerial.Id]]),
    CONSTRAINT {{ItemTrackingEntry.CkValues}} CHECK ({{ItemTrackingEntry.Direction}} IN (1, 2) AND {{ItemTrackingEntry.BaseQuantity}} > 0
        AND num_nonnulls({{ItemTrackingEntry.LotId}}, {{ItemTrackingEntry.SerialId}}) = 1
        AND ({{ItemTrackingEntry.SerialId}} IS NULL OR {{ItemTrackingEntry.BaseQuantity}} = 1)
        AND (({{ItemTrackingEntry.SerialId}} IS NULL) = ({{ItemTrackingEntry.SerialSeq}} IS NULL)))
);
CREATE UNIQUE INDEX {{ItemTrackingEntry.UqSerialSeq}} ON {{ItemTrackingEntry}} ({{ItemTrackingEntry.SerialId}}, {{ItemTrackingEntry.SerialSeq}}) WHERE {{ItemTrackingEntry.SerialId}} IS NOT NULL;
CREATE INDEX {{ItemTrackingEntry.IxLot}} ON {{ItemTrackingEntry}} ({{ItemTrackingEntry.ItemId}}, {{ItemTrackingEntry.WarehouseId}}, {{ItemTrackingEntry.LotId}});
CREATE INDEX {{ItemTrackingEntry.IxSerial}} ON {{ItemTrackingEntry}} ({{ItemTrackingEntry.SerialId}}, {{ItemTrackingEntry.Id}});
CREATE INDEX {{ItemTrackingEntry.IxPosting}} ON {{ItemTrackingEntry}} ({{ItemTrackingEntry.PostingId}}, {{ItemTrackingEntry.PostingLineNo}});

CREATE TABLE {{ItemTrackingBalance}} (
    {{ItemTrackingBalance.ItemId}} uuid NOT NULL,
    {{ItemTrackingBalance.WarehouseId}} uuid NOT NULL,
    {{ItemTrackingBalance.LotId}} uuid NOT NULL,
    {{ItemTrackingBalance.Quantity}} numeric(28,10) NOT NULL,
    {{ItemTrackingBalance.UpdatedAtUtc}} timestamptz NOT NULL,
    CONSTRAINT {{ItemTrackingBalance.Pk}} PRIMARY KEY ({{ItemTrackingBalance.ItemId}}, {{ItemTrackingBalance.WarehouseId}}, {{ItemTrackingBalance.LotId}}),
    CONSTRAINT {{ItemTrackingBalance.FkLot}} FOREIGN KEY ({{ItemTrackingBalance.LotId}}, {{ItemTrackingBalance.ItemId}}) REFERENCES [[ItemLot.Table]] ([[ItemLot.Id]], [[ItemLot.ItemId]]),
    CONSTRAINT {{ItemTrackingBalance.FkWarehouse}} FOREIGN KEY ({{ItemTrackingBalance.WarehouseId}}) REFERENCES [[Warehouse.Table]] ([[Warehouse.Id]]),
    CONSTRAINT {{ItemTrackingBalance.CkQuantity}} CHECK ({{ItemTrackingBalance.Quantity}} >= 0)
);

CREATE FUNCTION {{ItemTrackingEntry.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    line_item uuid;
    serial_item uuid;
    last_dir smallint;
    last_wh uuid;
    seq_no integer;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the tracking ledger is never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'tracking ledger entries are append-only'; END IF;
    SELECT l.[[StockPostingLine.ItemId]] INTO line_item FROM [[StockPostingLine.Table]] l WHERE l.[[StockPostingLine.PostingId]] = NEW.{{ItemTrackingEntry.PostingId}} AND l.[[StockPostingLine.LineNo]] = NEW.{{ItemTrackingEntry.PostingLineNo}};
    IF line_item IS DISTINCT FROM NEW.{{ItemTrackingEntry.ItemId}} THEN RAISE EXCEPTION 'a tracking entry names the item of its stock posting line'; END IF;
    IF NEW.{{ItemTrackingEntry.SerialId}} IS NOT NULL THEN
        SELECT s.[[ItemSerial.ItemId]] INTO serial_item FROM [[ItemSerial.Table]] s WHERE s.[[ItemSerial.Id]] = NEW.{{ItemTrackingEntry.SerialId}} FOR UPDATE;
        IF serial_item IS DISTINCT FROM NEW.{{ItemTrackingEntry.ItemId}} THEN RAISE EXCEPTION 'a serial entry names the item of its serial number'; END IF;
        SELECT count(*) INTO seq_no FROM {{ItemTrackingEntry}} c WHERE c.{{ItemTrackingEntry.SerialId}} = NEW.{{ItemTrackingEntry.SerialId}};
        NEW.{{ItemTrackingEntry.SerialSeq}} := seq_no + 1;
        SELECT e.{{ItemTrackingEntry.Direction}}, e.{{ItemTrackingEntry.WarehouseId}} INTO last_dir, last_wh FROM {{ItemTrackingEntry}} e WHERE e.{{ItemTrackingEntry.SerialId}} = NEW.{{ItemTrackingEntry.SerialId}} ORDER BY e.{{ItemTrackingEntry.SerialSeq}} DESC LIMIT 1;
        IF NEW.{{ItemTrackingEntry.Direction}} = 1 AND last_dir = 1 THEN RAISE EXCEPTION 'a serial number is in stock in one warehouse only'; END IF;
        IF NEW.{{ItemTrackingEntry.Direction}} = 2 AND (last_dir IS DISTINCT FROM 1 OR last_wh <> NEW.{{ItemTrackingEntry.WarehouseId}}) THEN RAISE EXCEPTION 'a serial number leaves only the warehouse it is in'; END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{ItemTrackingEntry.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{ItemTrackingEntry}} FOR EACH ROW EXECUTE FUNCTION {{ItemTrackingEntry.FnGuard}}();
CREATE TRIGGER {{ItemTrackingEntry.TrTruncate}} BEFORE TRUNCATE ON {{ItemTrackingEntry}} FOR EACH STATEMENT EXECUTE FUNCTION {{ItemTrackingEntry.FnGuard}}();

-- Commit-time agreement of a lot balance with its entries and of a serial state with its latest entry, checked from the entry side, the balance side and the serial side (a change on one side without the other aborts).
CREATE FUNCTION {{ItemTrackingEntry.FnCheck}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    cur numeric;
    total numeric;
    ss smallint;
    sw uuid;
    ld smallint;
    lw uuid;
BEGIN
    IF NEW.{{ItemTrackingEntry.SerialId}} IS NOT NULL THEN
        SELECT s.[[ItemSerial.State]], s.[[ItemSerial.WarehouseId]] INTO ss, sw FROM [[ItemSerial.Table]] s WHERE s.[[ItemSerial.Id]] = NEW.{{ItemTrackingEntry.SerialId}};
        SELECT e.{{ItemTrackingEntry.Direction}}, e.{{ItemTrackingEntry.WarehouseId}} INTO ld, lw FROM {{ItemTrackingEntry}} e WHERE e.{{ItemTrackingEntry.SerialId}} = NEW.{{ItemTrackingEntry.SerialId}} ORDER BY e.{{ItemTrackingEntry.SerialSeq}} DESC LIMIT 1;
        IF NOT COALESCE((ld = 1 AND ss = 1 AND sw = lw) OR (ld = 2 AND ss = 2 AND sw IS NULL), false) THEN RAISE EXCEPTION 'the state and warehouse of a serial number follow its latest tracking entry'; END IF;
    ELSE
        SELECT b.{{ItemTrackingBalance.Quantity}} INTO cur FROM {{ItemTrackingBalance}} b
            WHERE b.{{ItemTrackingBalance.ItemId}} = NEW.{{ItemTrackingEntry.ItemId}} AND b.{{ItemTrackingBalance.WarehouseId}} = NEW.{{ItemTrackingEntry.WarehouseId}} AND b.{{ItemTrackingBalance.LotId}} = NEW.{{ItemTrackingEntry.LotId}};
        IF NOT FOUND THEN RAISE EXCEPTION 'a lot entry needs its tracking balance row'; END IF;
        SELECT COALESCE(SUM(CASE e.{{ItemTrackingEntry.Direction}} WHEN 1 THEN e.{{ItemTrackingEntry.BaseQuantity}} ELSE -e.{{ItemTrackingEntry.BaseQuantity}} END), 0) INTO total FROM {{ItemTrackingEntry}} e
            WHERE e.{{ItemTrackingEntry.ItemId}} = NEW.{{ItemTrackingEntry.ItemId}} AND e.{{ItemTrackingEntry.WarehouseId}} = NEW.{{ItemTrackingEntry.WarehouseId}} AND e.{{ItemTrackingEntry.LotId}} = NEW.{{ItemTrackingEntry.LotId}};
        IF cur <> total THEN RAISE EXCEPTION 'the tracking balance of a lot equals the sum of its entries'; END IF;
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{ItemTrackingEntry.TrCheck}} AFTER INSERT ON {{ItemTrackingEntry}} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{ItemTrackingEntry.FnCheck}}();

CREATE FUNCTION {{ItemTrackingBalance.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'tracking balances are never emptied as a whole'; END IF;
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'a tracking balance is never deleted'; END IF;
    IF TG_OP = 'UPDATE' AND (NEW.{{ItemTrackingBalance.ItemId}} <> OLD.{{ItemTrackingBalance.ItemId}} OR NEW.{{ItemTrackingBalance.WarehouseId}} <> OLD.{{ItemTrackingBalance.WarehouseId}} OR NEW.{{ItemTrackingBalance.LotId}} <> OLD.{{ItemTrackingBalance.LotId}}) THEN
        RAISE EXCEPTION 'only the quantity of a tracking balance can change';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{ItemTrackingBalance.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{ItemTrackingBalance}} FOR EACH ROW EXECUTE FUNCTION {{ItemTrackingBalance.FnGuard}}();
CREATE TRIGGER {{ItemTrackingBalance.TrTruncate}} BEFORE TRUNCATE ON {{ItemTrackingBalance}} FOR EACH STATEMENT EXECUTE FUNCTION {{ItemTrackingBalance.FnGuard}}();

CREATE FUNCTION {{ItemTrackingBalance.FnCheck}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    cur numeric;
    total numeric;
BEGIN
    SELECT b.{{ItemTrackingBalance.Quantity}} INTO cur FROM {{ItemTrackingBalance}} b
        WHERE b.{{ItemTrackingBalance.ItemId}} = NEW.{{ItemTrackingBalance.ItemId}} AND b.{{ItemTrackingBalance.WarehouseId}} = NEW.{{ItemTrackingBalance.WarehouseId}} AND b.{{ItemTrackingBalance.LotId}} = NEW.{{ItemTrackingBalance.LotId}};
    SELECT COALESCE(SUM(CASE e.{{ItemTrackingEntry.Direction}} WHEN 1 THEN e.{{ItemTrackingEntry.BaseQuantity}} ELSE -e.{{ItemTrackingEntry.BaseQuantity}} END), 0) INTO total FROM {{ItemTrackingEntry}} e
        WHERE e.{{ItemTrackingEntry.ItemId}} = NEW.{{ItemTrackingBalance.ItemId}} AND e.{{ItemTrackingEntry.WarehouseId}} = NEW.{{ItemTrackingBalance.WarehouseId}} AND e.{{ItemTrackingEntry.LotId}} = NEW.{{ItemTrackingBalance.LotId}};
    IF cur <> total THEN RAISE EXCEPTION 'a tracking balance changes only together with its entries'; END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{ItemTrackingBalance.TrCheck}} AFTER INSERT OR UPDATE ON {{ItemTrackingBalance}} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{ItemTrackingBalance.FnCheck}}();

-- Two NEW triggers (one new function) on the serial register of migration 0054 (its own function and triggers are untouched): a serial row, new (INSERT) or changed (UPDATE of its state or warehouse), agrees at commit with its latest tracking entry, so a serial is never registered in stock without an IN entry for that warehouse and its state changes only together with an entry.
CREATE FUNCTION {{ItemSerialTrace.FnCheck}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    ss smallint;
    sw uuid;
    ld smallint;
    lw uuid;
BEGIN
    SELECT s.[[ItemSerial.State]], s.[[ItemSerial.WarehouseId]] INTO ss, sw FROM [[ItemSerial.Table]] s WHERE s.[[ItemSerial.Id]] = NEW.[[ItemSerial.Id]];
    SELECT e.{{ItemTrackingEntry.Direction}}, e.{{ItemTrackingEntry.WarehouseId}} INTO ld, lw FROM {{ItemTrackingEntry}} e WHERE e.{{ItemTrackingEntry.SerialId}} = NEW.[[ItemSerial.Id]] ORDER BY e.{{ItemTrackingEntry.SerialSeq}} DESC LIMIT 1;
    IF NOT COALESCE((ld = 1 AND ss = 1 AND sw = lw) OR (ld = 2 AND ss = 2 AND sw IS NULL), false) THEN RAISE EXCEPTION 'a serial number is registered in stock, or changes its state, only together with a tracking entry'; END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{ItemSerialTrace.TrCheck}} AFTER UPDATE ON [[ItemSerial.Table]] DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
    WHEN (OLD.[[ItemSerial.State]] IS DISTINCT FROM NEW.[[ItemSerial.State]] OR OLD.[[ItemSerial.WarehouseId]] IS DISTINCT FROM NEW.[[ItemSerial.WarehouseId]]) EXECUTE FUNCTION {{ItemSerialTrace.FnCheck}}();
CREATE CONSTRAINT TRIGGER {{ItemSerialTrace.TrInsertCheck}} AFTER INSERT ON [[ItemSerial.Table]] DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{ItemSerialTrace.FnCheck}}();

REVOKE ALL ON TABLE {{TrackingGate}} FROM PUBLIC;
REVOKE ALL ON TABLE {{ItemTrackingLine}} FROM PUBLIC;
REVOKE ALL ON TABLE {{ItemTrackingEntry}} FROM PUBLIC;
REVOKE ALL ON TABLE {{ItemTrackingBalance}} FROM PUBLIC;
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.tracking-ledger.v1:" + token).digest("hex").slice(0, 8);

// Collision scan: every physical name used by an EARLIER migration (the numbered SQL files of both databases; every name a dictionary holds also appears in the SQL of its migration). Migrations of the same or a later number are
// NOT scanned: they may legitimately reference the names this migration creates (a later migration, or this one for names it reuses), and scanning them would break a merged generator's --check.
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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0056-tracking-ledger.cjs for the company migration of the tracking ledger and its activation gate state (Phase 3.8C slice S2a). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// TrackingGate, ItemTrackingLine, ItemTrackingEntry and ItemTrackingBalance name the new tables together with their columns, constraints, indexes, functions and triggers; ItemSerialTrace names the function and trigger added to the serial register of migration 0054.\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> TrackingLedgerMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated tracking-ledger schema differs from the committed files"); process.exit(1); }
  console.log("tracking-ledger schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
