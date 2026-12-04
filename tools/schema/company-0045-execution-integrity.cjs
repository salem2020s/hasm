#!/usr/bin/env node
// Deterministic generator for the company migration of Phase 3.13 slice S3g "execution integrity" (number 0045, allocated by merge order; to renumber, change MIGRATION below and
// rename the committed SQL file; the name seed does NOT contain the number, so a renumbering touches nothing else).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{DocumentPhysicalEventLine.Quantity}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.execution-integrity.v1:" + token)
// (same rules as tools/schema/company-0030-document-links.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist (migrations 0012, 0016, 0017, 0028, 0030, 0039, 0044) are written
// [[Entity.Name]] and resolved from the committed generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0045-execution-integrity.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0045";   // company migration number (merge order); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_execution_integrity.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.ExecutionIntegrity.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map([...parseDictionary("CompanySchema.Commercial.cs"), ...parseDictionary("CompanySchema.CommercialApproval.cs"), ...parseDictionary("CompanySchema.DocumentLink.cs"), ...parseDictionary("CompanySchema.StockDocuments.cs"), ...parseDictionary("CompanySchema.Costing.cs"), ...parseDictionary("CompanySchema.Inventory.cs"), ...parseDictionary("CompanySchema.StockPosting.cs"), ...parseDictionary("CompanySchema.StockReversal.cs"), ...parseDictionary("CompanySchema.ShortClose.cs"), ...parseDictionary("CompanySchema.PhysicalEvent.cs")]);
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE (review L5 of PR 258): the trigger functions of the template are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds no CREATE and no
// TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise), so nothing in pg_temp or public can shadow them. This comment is outside the SQL template: the generated SQL is unchanged.
const TEMPLATE = `-- Migration ${MIGRATION}: execution integrity of commercial documents (Phase 3.13 slice S3g, guards G0 to G6 of docs/PHASE-3.13-D272-INVARIANT-DESIGN.md section 6.1). Forward-only and ADDITIVE: ONE new column with its guards on the
-- commercial document table, TWO new tables, new guard functions and triggers on the link, physical event, event line and stock posting reversal tables; no existing function is dropped or replaced (the 0028, 0029, 0030, 0039
-- and 0044 functions are untouched), no existing row is read or modified, nothing is seeded. Opaque physical names (D-029) generated deterministically by tools/schema/company-0045-execution-integrity.cjs (logical
-- dictionary: CompanySchema.ExecutionIntegrity.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: the DATABASE side of the invariant "every physically delivered quantity generates exactly one inventory movement" (D-273). NOTHING in the application writes a role, a type role or a line source yet
-- (slice 3.13-S3h wires them), so every document has PhysicalRole 0 and the guards are INERT: the link, event line, event and approval guards apply only when at least one participating document has a role other than 0
-- (a pair of role 0 documents, an event of a role 0 document and a role 0 approval behave exactly as before this migration); G6 (stock posting reversal) is NOT role-gated: it refuses whenever a physical event names the posting's stock document
-- (no production event exists); a document of role 0 writes no type role row. Company mode policy (G7, owner question OQ-3) is NOT part of this migration and nothing here
-- depends on a default mode.
-- Roles: 0 none (orders, quotations, legacy), 1 invoice-like (executing when its mode is direct 1; COVERED by deliveries when its mode is separate 2), 2 delivery or receipt (separate mode only: a CHECK), 3 return.
-- Executing = role 2, or role 1 with mode 1. Stock-bearing line = the item type of its item is goods (1).
-- Invariants enforced by PostgreSQL:
--   * a document keeps its role (immutable), a role of 2 only with the separate mode (CHECK), and every document of one type carries the role of that type (CommercialTypeRole: append-only; its primary key serialises two
--     concurrent first documents of a type, the second waits on the unique index and then compares: no lock-free read decides);
--   * G0 a link joins lines of the same item and the same unit (kinds 1, 2, 3); G2 no link between two executing documents (kinds 1, 2), kind 4 never touches an executing document, a separate-mode invoice is covered only by
--     executing source lines, a return (kind 3) names an executing source line and a role 3 return document; G3 the links from a NON-executing source line (an order) into executing documents never exceed its quantity
--     minus its short-closed quantity; G4 invoicing from an executing line: invoiced + new + returned <= executed (insert-time rule, not fired by a return); all take the 0030 lock order (documents FOR SHARE in id order, then
--     lines FOR NO KEY UPDATE in id order) so concurrent links serialise on the line and never deadlock with a link, short close or document edit; any isolation level other than READ COMMITTED is refused;
--   * G1 an outbound or inbound event line carries the WHOLE quantity of its document line and a document line has at most one such event line across all events of its document;
--   * G5 at COMMIT (DEFERRED constraint trigger on the transition to approved) an executing document has an event line with its whole quantity for every stock-bearing line; a separate-mode invoice has no event and every
--     stock-bearing line is covered by links from executing source lines of the same item and unit to exactly its quantity (delivery-first, OQ-1); an event is refused outright for a separate-mode invoice;
--   * G6 a stock posting whose stock document is named by a physical event cannot be reversed as a stock document;
--   * CommercialLineSource (the pre-approval relationship) is written and removed only while its target document is a draft (the target row is share-locked), never changed, never truncated; it is not a link and not a
--     reservation: no derived quantity reads it.

ALTER TABLE [[CommercialDocument.Table]] ADD COLUMN {{CommercialDocumentRole.PhysicalRole}} smallint NOT NULL DEFAULT 0;
ALTER TABLE [[CommercialDocument.Table]] ADD CONSTRAINT {{CommercialDocumentRole.CkRole}} CHECK ({{CommercialDocumentRole.PhysicalRole}} IN (0, 1, 2, 3) AND ({{CommercialDocumentRole.PhysicalRole}} <> 2 OR [[CommercialDocument.Mode]] = 2));

CREATE TABLE {{CommercialTypeRole}} (
    {{CommercialTypeRole.DocType}} varchar(40) NOT NULL,
    {{CommercialTypeRole.Role}} smallint NOT NULL,
    {{CommercialTypeRole.CreatedAtUtc}} timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT {{CommercialTypeRole.Pk}} PRIMARY KEY ({{CommercialTypeRole.DocType}}),
    CONSTRAINT {{CommercialTypeRole.CkRole}} CHECK ({{CommercialTypeRole.Role}} IN (0, 1, 2, 3))
);

CREATE FUNCTION {{CommercialTypeRole.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'type roles are append-only'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CommercialTypeRole.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{CommercialTypeRole}} FOR EACH ROW EXECUTE FUNCTION {{CommercialTypeRole.FnGuard}}();
CREATE TRIGGER {{CommercialTypeRole.TrTruncate}} BEFORE TRUNCATE ON {{CommercialTypeRole}} FOR EACH STATEMENT EXECUTE FUNCTION {{CommercialTypeRole.FnGuard}}();
REVOKE ALL ON TABLE {{CommercialTypeRole}} FROM PUBLIC;

-- every document with a role carries the role of its type: the first document with a role other than 0 fixes it (INSERT ... ON CONFLICT DO NOTHING waits for a concurrent first insert of the same type to commit or abort),
-- later documents compare. A document with role 0 writes NOTHING here (so a type that never has a role stays out of the table and the migration stays inert); it is only refused when its type already has another role.
-- A reader that cannot see the row (another isolation level) finds NULL and refuses: fail closed.
CREATE FUNCTION {{CommercialDocumentRole.FnTypeRole}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    trole smallint;
BEGIN
    IF NEW.{{CommercialDocumentRole.PhysicalRole}} <> 0 THEN
        INSERT INTO {{CommercialTypeRole}} ({{CommercialTypeRole.DocType}}, {{CommercialTypeRole.Role}}) VALUES (NEW.[[CommercialDocument.DocType]], NEW.{{CommercialDocumentRole.PhysicalRole}}) ON CONFLICT ({{CommercialTypeRole.DocType}}) DO NOTHING;
    END IF;
    SELECT t.{{CommercialTypeRole.Role}} INTO trole FROM {{CommercialTypeRole}} t WHERE t.{{CommercialTypeRole.DocType}} = NEW.[[CommercialDocument.DocType]];
    IF trole IS NOT NULL AND trole IS DISTINCT FROM NEW.{{CommercialDocumentRole.PhysicalRole}} THEN RAISE EXCEPTION 'a document carries the physical role of its type'; END IF;
    IF trole IS NULL AND NEW.{{CommercialDocumentRole.PhysicalRole}} <> 0 THEN RAISE EXCEPTION 'the physical role of the type cannot be determined'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CommercialDocumentRole.TrTypeRole}} BEFORE INSERT ON [[CommercialDocument.Table]] FOR EACH ROW EXECUTE FUNCTION {{CommercialDocumentRole.FnTypeRole}}();

CREATE FUNCTION {{CommercialDocumentRole.FnImmutable}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.{{CommercialDocumentRole.PhysicalRole}} IS DISTINCT FROM OLD.{{CommercialDocumentRole.PhysicalRole}} THEN RAISE EXCEPTION 'the physical role of a document never changes'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{CommercialDocumentRole.TrImmutable}} BEFORE UPDATE ON [[CommercialDocument.Table]] FOR EACH ROW EXECUTE FUNCTION {{CommercialDocumentRole.FnImmutable}}();

CREATE TABLE {{CommercialLineSource}} (
    {{CommercialLineSource.Id}} uuid NOT NULL DEFAULT gen_random_uuid(),
    {{CommercialLineSource.TargetDocumentId}} uuid NOT NULL,
    {{CommercialLineSource.TargetLineNo}} integer NOT NULL,
    {{CommercialLineSource.SourceLineId}} uuid NOT NULL,
    {{CommercialLineSource.Kind}} smallint NOT NULL,
    {{CommercialLineSource.Quantity}} numeric(28,10) NOT NULL,
    {{CommercialLineSource.CreatedBy}} uuid NOT NULL,
    {{CommercialLineSource.CreatedAtUtc}} timestamptz NOT NULL,
    CONSTRAINT {{CommercialLineSource.Pk}} PRIMARY KEY ({{CommercialLineSource.Id}}),
    CONSTRAINT {{CommercialLineSource.FkTargetDocument}} FOREIGN KEY ({{CommercialLineSource.TargetDocumentId}}) REFERENCES [[CommercialDocument.Table]] ([[CommercialDocument.Id]]),
    CONSTRAINT {{CommercialLineSource.FkSourceLine}} FOREIGN KEY ({{CommercialLineSource.SourceLineId}}) REFERENCES [[CommercialDocumentLine.Table]] ([[CommercialDocumentLine.Id]]),
    CONSTRAINT {{CommercialLineSource.CkValues}} CHECK ({{CommercialLineSource.TargetLineNo}} BETWEEN 1 AND 10000 AND {{CommercialLineSource.Kind}} IN (1, 2, 3) AND {{CommercialLineSource.Quantity}} > 0 AND {{CommercialLineSource.Quantity}} < 1000000000)
);
CREATE UNIQUE INDEX {{CommercialLineSource.UqSource}} ON {{CommercialLineSource}} ({{CommercialLineSource.TargetDocumentId}}, {{CommercialLineSource.TargetLineNo}}, {{CommercialLineSource.SourceLineId}}, {{CommercialLineSource.Kind}});
CREATE INDEX {{CommercialLineSource.IxSourceLine}} ON {{CommercialLineSource}} ({{CommercialLineSource.SourceLineId}});

-- a line source is written and removed (draft lines are replaced by DELETE and INSERT, D-055) only while its target document is a draft; the target row is share-locked first, so a concurrent submit waits and sees the row
CREATE FUNCTION {{CommercialLineSource.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    tdoc uuid; tstatus smallint;
BEGIN
    IF TG_OP NOT IN ('INSERT', 'DELETE') THEN RAISE EXCEPTION 'line sources are never changed'; END IF;
    IF TG_OP = 'INSERT' THEN tdoc := NEW.{{CommercialLineSource.TargetDocumentId}}; ELSE tdoc := OLD.{{CommercialLineSource.TargetDocumentId}}; END IF;
    PERFORM 1 FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] = tdoc FOR SHARE;
    SELECT d.[[CommercialDocument.Status]] INTO tstatus FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] = tdoc;
    IF tstatus IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'line sources are written and removed only while the target document is a draft'; END IF;
    IF TG_OP = 'INSERT' THEN RETURN NEW; END IF;
    RETURN OLD;
END;
$$;
CREATE TRIGGER {{CommercialLineSource.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{CommercialLineSource}} FOR EACH ROW EXECUTE FUNCTION {{CommercialLineSource.FnGuard}}();
CREATE TRIGGER {{CommercialLineSource.TrTruncate}} BEFORE TRUNCATE ON {{CommercialLineSource}} FOR EACH STATEMENT EXECUTE FUNCTION {{CommercialLineSource.FnGuard}}();
REVOKE ALL ON TABLE {{CommercialLineSource}} FROM PUBLIC;

-- G0, G2, G3 and G4 on every new link. Lock order of 0030 (the two documents FOR SHARE in id order, then the two lines FOR NO KEY UPDATE in id order, BEFORE any sum is read). A pair of role 0 documents is not judged (inert).
CREATE FUNCTION {{ExecutionLinkGuard.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    frole smallint; fmode smallint; trole smallint; tmode smallint; fexec boolean; texec boolean;
    fitem uuid; funit uuid; fqty numeric; titem uuid; tunit uuid; used numeric; closed numeric; executed numeric; invoiced numeric; returned numeric;
BEGIN
    PERFORM 1 FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] IN (NEW.[[DocumentLink.FromDocumentId]], NEW.[[DocumentLink.ToDocumentId]]) ORDER BY d.[[CommercialDocument.Id]] FOR SHARE;
    SELECT d.{{CommercialDocumentRole.PhysicalRole}}, d.[[CommercialDocument.Mode]] INTO frole, fmode FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] = NEW.[[DocumentLink.FromDocumentId]];
    SELECT d.{{CommercialDocumentRole.PhysicalRole}}, d.[[CommercialDocument.Mode]] INTO trole, tmode FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] = NEW.[[DocumentLink.ToDocumentId]];
    IF COALESCE(frole, 0) = 0 AND COALESCE(trole, 0) = 0 THEN RETURN NEW; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'a link of an executing document is written at READ COMMITTED only'; END IF;
    PERFORM 1 FROM [[CommercialDocumentLine.Table]] l WHERE l.[[CommercialDocumentLine.Id]] IN (NEW.[[DocumentLink.FromLineId]], NEW.[[DocumentLink.ToLineId]]) ORDER BY l.[[CommercialDocumentLine.Id]] FOR NO KEY UPDATE;
    SELECT l.[[CommercialDocumentLine.ItemId]], l.[[CommercialDocumentLine.UnitId]], l.[[CommercialDocumentLine.Quantity]] INTO fitem, funit, fqty FROM [[CommercialDocumentLine.Table]] l WHERE l.[[CommercialDocumentLine.Id]] = NEW.[[DocumentLink.FromLineId]];
    SELECT l.[[CommercialDocumentLine.ItemId]], l.[[CommercialDocumentLine.UnitId]] INTO titem, tunit FROM [[CommercialDocumentLine.Table]] l WHERE l.[[CommercialDocumentLine.Id]] = NEW.[[DocumentLink.ToLineId]];
    fexec := frole = 2 OR (frole = 1 AND fmode = 1);
    texec := trole = 2 OR (trole = 1 AND tmode = 1);
    -- G0: the same item and the same unit (a defined unit conversion would be a later additive guard)
    IF NEW.[[DocumentLink.Kind]] IN (1, 2, 3) AND (fitem IS DISTINCT FROM titem OR funit IS DISTINCT FROM tunit) THEN RAISE EXCEPTION 'a link joins lines of the same item and the same unit'; END IF;
    -- G2: no link between two executing documents; an amendment never touches an executing document; a separate-mode invoice is covered by executing sources; a return names an executing source and a return document
    IF NEW.[[DocumentLink.Kind]] IN (1, 2) AND fexec AND texec THEN RAISE EXCEPTION 'a link never joins two executing documents'; END IF;
    IF NEW.[[DocumentLink.Kind]] = 4 AND (fexec OR texec) THEN RAISE EXCEPTION 'an amendment never touches an executing document'; END IF;
    IF NEW.[[DocumentLink.Kind]] = 2 AND trole = 1 AND tmode = 2 AND NOT fexec THEN RAISE EXCEPTION 'a separate-mode invoice is covered by an executing source only'; END IF;
    IF NEW.[[DocumentLink.Kind]] = 3 AND (NOT fexec OR trole IS DISTINCT FROM 3) THEN RAISE EXCEPTION 'a return names an executing source line and a return document'; END IF;
    -- G3: the links of a non-executing source line (an order) into executing documents never exceed its quantity minus its short-closed quantity (the source line is locked: concurrent links serialise here)
    IF NEW.[[DocumentLink.Kind]] IN (1, 2) AND NOT fexec AND texec THEN
        SELECT COALESCE(sum(k.[[DocumentLink.Quantity]]), 0) INTO used FROM [[DocumentLink.Table]] k JOIN [[CommercialDocument.Table]] d ON d.[[CommercialDocument.Id]] = k.[[DocumentLink.ToDocumentId]]
            WHERE k.[[DocumentLink.FromLineId]] = NEW.[[DocumentLink.FromLineId]] AND k.[[DocumentLink.Kind]] IN (1, 2) AND (d.{{CommercialDocumentRole.PhysicalRole}} = 2 OR (d.{{CommercialDocumentRole.PhysicalRole}} = 1 AND d.[[CommercialDocument.Mode]] = 1));
        SELECT COALESCE(sum(s.[[DocumentShortClose.Quantity]]), 0) INTO closed FROM [[DocumentShortClose.Table]] s WHERE s.[[DocumentShortClose.LineId]] = NEW.[[DocumentLink.FromLineId]];
        IF used + NEW.[[DocumentLink.Quantity]] > fqty - closed THEN RAISE EXCEPTION 'the executions of a source line never exceed its quantity minus its short-closed quantity'; END IF;
    END IF;
    -- G4: invoicing from an executing line: invoiced + new + returned <= executed (not fired by a return, so a return of goods already invoiced stays allowed)
    IF NEW.[[DocumentLink.Kind]] = 2 AND fexec THEN
        SELECT COALESCE(sum(x.[[DocumentPhysicalEventLine.Quantity]]), 0) INTO executed FROM [[DocumentPhysicalEventLine.Table]] x JOIN [[DocumentPhysicalEvent.Table]] e ON e.[[DocumentPhysicalEvent.Id]] = x.[[DocumentPhysicalEventLine.EventId]]
            WHERE x.[[DocumentPhysicalEventLine.DocumentLineId]] = NEW.[[DocumentLink.FromLineId]] AND e.[[DocumentPhysicalEvent.Kind]] IN (1, 2);
        SELECT COALESCE(sum(k.[[DocumentLink.Quantity]]), 0) INTO invoiced FROM [[DocumentLink.Table]] k WHERE k.[[DocumentLink.FromLineId]] = NEW.[[DocumentLink.FromLineId]] AND k.[[DocumentLink.Kind]] = 2;
        SELECT COALESCE(sum(k.[[DocumentLink.Quantity]]), 0) INTO returned FROM [[DocumentLink.Table]] k WHERE k.[[DocumentLink.FromLineId]] = NEW.[[DocumentLink.FromLineId]] AND k.[[DocumentLink.Kind]] = 3;
        IF invoiced + NEW.[[DocumentLink.Quantity]] + returned > executed THEN RAISE EXCEPTION 'invoiced plus returned quantity never exceeds the executed quantity'; END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{ExecutionLinkGuard.TrGuard}} BEFORE INSERT ON [[DocumentLink.Table]] FOR EACH ROW EXECUTE FUNCTION {{ExecutionLinkGuard.FnGuard}}();

-- an event of a separate-mode invoice is refused outright (I2: the invoice executes nothing, its deliveries do)
CREATE FUNCTION {{ExecutionEventGuard.FnEvent}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    drole smallint; dmode smallint;
BEGIN
    SELECT d.{{CommercialDocumentRole.PhysicalRole}}, d.[[CommercialDocument.Mode]] INTO drole, dmode FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] = NEW.[[DocumentPhysicalEvent.DocumentId]];
    IF drole = 1 AND dmode = 2 THEN RAISE EXCEPTION 'a separate-mode invoice has no physical event'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{ExecutionEventGuard.TrEvent}} BEFORE INSERT ON [[DocumentPhysicalEvent.Table]] FOR EACH ROW EXECUTE FUNCTION {{ExecutionEventGuard.FnEvent}}();

-- G1: an outbound or inbound event line of a document with a role carries the WHOLE quantity of its document line, and a document line has at most one such event line across all events of its document. The document line is
-- locked FOR NO KEY UPDATE first (two direct inserts hold the event document lock only FOR SHARE), so two concurrent events for one line serialise here.
CREATE FUNCTION {{ExecutionEventGuard.FnLine}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    edoc uuid; ekind smallint; drole smallint; ldoc uuid; lqty numeric;
BEGIN
    SELECT e.[[DocumentPhysicalEvent.DocumentId]], e.[[DocumentPhysicalEvent.Kind]] INTO edoc, ekind FROM [[DocumentPhysicalEvent.Table]] e WHERE e.[[DocumentPhysicalEvent.Id]] = NEW.[[DocumentPhysicalEventLine.EventId]];
    SELECT d.{{CommercialDocumentRole.PhysicalRole}} INTO drole FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] = edoc;
    IF edoc IS NULL OR ekind NOT IN (1, 2) OR COALESCE(drole, 0) = 0 THEN RETURN NEW; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'an event line of an executing document is written at READ COMMITTED only'; END IF;
    PERFORM 1 FROM [[CommercialDocumentLine.Table]] l WHERE l.[[CommercialDocumentLine.Id]] = NEW.[[DocumentPhysicalEventLine.DocumentLineId]] FOR NO KEY UPDATE;
    SELECT l.[[CommercialDocumentLine.DocumentId]], l.[[CommercialDocumentLine.Quantity]] INTO ldoc, lqty FROM [[CommercialDocumentLine.Table]] l WHERE l.[[CommercialDocumentLine.Id]] = NEW.[[DocumentPhysicalEventLine.DocumentLineId]];
    IF ldoc IS DISTINCT FROM edoc THEN RETURN NEW; END IF;
    IF NEW.[[DocumentPhysicalEventLine.Quantity]] <> lqty THEN RAISE EXCEPTION 'an event line carries the whole quantity of its document line'; END IF;
    IF EXISTS (SELECT 1 FROM [[DocumentPhysicalEventLine.Table]] x JOIN [[DocumentPhysicalEvent.Table]] e2 ON e2.[[DocumentPhysicalEvent.Id]] = x.[[DocumentPhysicalEventLine.EventId]]
               WHERE x.[[DocumentPhysicalEventLine.DocumentLineId]] = NEW.[[DocumentPhysicalEventLine.DocumentLineId]] AND e2.[[DocumentPhysicalEvent.Kind]] IN (1, 2)) THEN
        RAISE EXCEPTION 'a document line has at most one executing event line';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{ExecutionEventGuard.TrLine}} BEFORE INSERT ON [[DocumentPhysicalEventLine.Table]] FOR EACH ROW EXECUTE FUNCTION {{ExecutionEventGuard.FnLine}}();

-- G5: completeness at COMMIT of the transition to approved (a DEFERRED constraint trigger, so the events and links the approving transaction writes after the status change are all visible)
CREATE FUNCTION {{CommercialDocumentRole.FnApproval}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.{{CommercialDocumentRole.PhysicalRole}} IN (0, 3) THEN RETURN NULL; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'the approval of an executing document is committed at READ COMMITTED only'; END IF;
    IF NEW.{{CommercialDocumentRole.PhysicalRole}} = 2 OR NEW.[[CommercialDocument.Mode]] = 1 THEN
        IF EXISTS (SELECT 1 FROM [[CommercialDocumentLine.Table]] l JOIN [[Item.Table]] i ON i.[[Item.Id]] = l.[[CommercialDocumentLine.ItemId]]
                   WHERE l.[[CommercialDocumentLine.DocumentId]] = NEW.[[CommercialDocument.Id]] AND i.[[Item.ItemType]] = 1
                     AND NOT EXISTS (SELECT 1 FROM [[DocumentPhysicalEventLine.Table]] x JOIN [[DocumentPhysicalEvent.Table]] e ON e.[[DocumentPhysicalEvent.Id]] = x.[[DocumentPhysicalEventLine.EventId]]
                                     WHERE e.[[DocumentPhysicalEvent.DocumentId]] = NEW.[[CommercialDocument.Id]] AND e.[[DocumentPhysicalEvent.Kind]] IN (1, 2)
                                       AND x.[[DocumentPhysicalEventLine.DocumentLineId]] = l.[[CommercialDocumentLine.Id]] AND x.[[DocumentPhysicalEventLine.Quantity]] = l.[[CommercialDocumentLine.Quantity]])) THEN
            RAISE EXCEPTION 'an approved executing document has an event line with its whole quantity for every stock line';
        END IF;
    ELSE
        IF EXISTS (SELECT 1 FROM [[DocumentPhysicalEvent.Table]] e WHERE e.[[DocumentPhysicalEvent.DocumentId]] = NEW.[[CommercialDocument.Id]]) THEN
            RAISE EXCEPTION 'a separate-mode invoice has no physical event';
        END IF;
        IF EXISTS (SELECT 1 FROM [[CommercialDocumentLine.Table]] l JOIN [[Item.Table]] i ON i.[[Item.Id]] = l.[[CommercialDocumentLine.ItemId]]
                   WHERE l.[[CommercialDocumentLine.DocumentId]] = NEW.[[CommercialDocument.Id]] AND i.[[Item.ItemType]] = 1
                     AND l.[[CommercialDocumentLine.Quantity]] <> COALESCE((SELECT sum(k.[[DocumentLink.Quantity]]) FROM [[DocumentLink.Table]] k
                                JOIN [[CommercialDocument.Table]] sd ON sd.[[CommercialDocument.Id]] = k.[[DocumentLink.FromDocumentId]]
                                JOIN [[CommercialDocumentLine.Table]] sl ON sl.[[CommercialDocumentLine.Id]] = k.[[DocumentLink.FromLineId]]
                                WHERE k.[[DocumentLink.ToLineId]] = l.[[CommercialDocumentLine.Id]] AND k.[[DocumentLink.Kind]] = 2
                                  AND (sd.{{CommercialDocumentRole.PhysicalRole}} = 2 OR (sd.{{CommercialDocumentRole.PhysicalRole}} = 1 AND sd.[[CommercialDocument.Mode]] = 1))
                                  AND sl.[[CommercialDocumentLine.ItemId]] = l.[[CommercialDocumentLine.ItemId]] AND sl.[[CommercialDocumentLine.UnitId]] = l.[[CommercialDocumentLine.UnitId]]), 0)) THEN
            RAISE EXCEPTION 'a separate-mode invoice is covered by executing source lines for the whole quantity of every stock line';
        END IF;
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{CommercialDocumentRole.TrApproval}} AFTER UPDATE ON [[CommercialDocument.Table]] DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
    WHEN (OLD.[[CommercialDocument.Status]] IS DISTINCT FROM 3 AND NEW.[[CommercialDocument.Status]] = 3) EXECUTE FUNCTION {{CommercialDocumentRole.FnApproval}}();

-- G6: a stock posting whose stock document is named by a physical event is owned by a commercial document and is not reversed as a stock document
CREATE FUNCTION {{ExecutionReversalGuard.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM [[StockPosting.Table]] p JOIN [[DocumentPhysicalEvent.Table]] e ON e.[[DocumentPhysicalEvent.StockDocumentId]] = p.[[StockPosting.DocumentId]]
               WHERE p.[[StockPosting.Id]] = NEW.[[StockPostingReversal.PostingId]]) THEN
        RAISE EXCEPTION 'a stock posting owned by a commercial document is not reversed as a stock document';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{ExecutionReversalGuard.TrGuard}} BEFORE INSERT ON [[StockPostingReversal.Table]] FOR EACH ROW EXECUTE FUNCTION {{ExecutionReversalGuard.FnGuard}}();
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.execution-integrity.v1:" + token).digest("hex").slice(0, 8);

function existingNames() {
  const names = new Set();
  const scan = (dir) => {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
      const p = path.join(dir, e.name);
      if (e.isDirectory()) { if (e.name !== "bin" && e.name !== "obj") scan(p); continue; }
      if (p === outSql || p === outCs) continue;
      if (/\d{4}_company_accounting_event_record\.sql$/.test(p)) continue;   // a later migration (0052, S4d3-5g): it REFERENCES the names of this one
      if (/\d{4}_company_revenue_recognition_record\.sql$/.test(p)) continue;   // a later migration (0053, S4d-6c): it REFERENCES the names of this one
      if (/\d{4}_company_flow_mode\.sql$|CompanySchema\.FlowMode\.cs$/.test(p)) continue;   // a later migration (0048, G7): it REFERENCES the names of this one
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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0045-execution-integrity.cjs for the company migration of Phase 3.13 slice S3g (execution integrity). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// CommercialTypeRole and CommercialLineSource name the new tables; CommercialDocumentRole names the column, constraints, functions and triggers added to the document table; the ExecutionLinkGuard, ExecutionEventGuard and ExecutionReversalGuard entities name the guards added to the link, event, event line and stock posting reversal tables.\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> ExecutionIntegrityMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated execution-integrity schema differs from the committed files"); process.exit(1); }
  console.log("execution-integrity schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
