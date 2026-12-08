-- Migration 0061: the tracking reassignment document and the second parent of tracking entries (Phase 3.8C slice S4b, CQ-14 (a), plan docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md S4b and OQ-7, owner decisions D-219, D-256 and D-485).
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

CREATE TABLE t_e4359e80 (
    c_cceebe2b uuid NOT NULL,
    c_cab1aba7 smallint NOT NULL,
    c_122e5660 uuid NOT NULL,
    c_b0c40d67 date NOT NULL,
    c_bdeb33a2 varchar(100) NULL,
    c_d9a596de varchar(500) NOT NULL,
    c_18a16e04 varchar(60) NULL,
    c_de12b7bf uuid NULL,
    c_d8518703 bigint NOT NULL,
    c_b5390ba2 uuid NOT NULL,
    c_089a3b24 timestamptz NOT NULL,
    c_ae60e31c uuid NOT NULL,
    c_7619b15e timestamptz NOT NULL,
    c_5e21ab86 uuid NULL,
    c_cd3b81f0 timestamptz NULL,
    c_55da850b uuid NULL,
    c_d88d48df timestamptz NULL,
    c_5e714cfa varchar(500) NULL,
    c_94dd9a4c uuid NULL,
    c_0ad78df2 timestamptz NULL,
    c_4a5efe13 varchar(500) NULL,
    CONSTRAINT k_4761a070 PRIMARY KEY (c_cceebe2b),
    CONSTRAINT k_dbc2fc96 FOREIGN KEY (c_122e5660) REFERENCES t_d2006f04 (c_a9f73cc2),
    CONSTRAINT k_95545d84 FOREIGN KEY (c_de12b7bf) REFERENCES t_4b5bb222 (c_cae1c56a),
    CONSTRAINT k_4537350f CHECK (c_cab1aba7 IN (1, 2, 3, 4, 5) AND c_d8518703 >= 1
        AND c_d9a596de = btrim(c_d9a596de) AND char_length(c_d9a596de) >= 1
        AND (c_bdeb33a2 IS NULL OR (c_bdeb33a2 = btrim(c_bdeb33a2) AND char_length(c_bdeb33a2) >= 1))
        AND (c_5e714cfa IS NULL OR (c_5e714cfa = btrim(c_5e714cfa) AND char_length(c_5e714cfa) >= 1))
        AND (c_4a5efe13 IS NULL OR (c_4a5efe13 = btrim(c_4a5efe13) AND char_length(c_4a5efe13) >= 1))),
    CONSTRAINT k_8868bf36 CHECK (
           (c_cab1aba7 = 1 AND c_5e21ab86 IS NULL AND c_cd3b81f0 IS NULL AND c_55da850b IS NULL AND c_d88d48df IS NULL
               AND c_94dd9a4c IS NULL AND c_0ad78df2 IS NULL AND c_18a16e04 IS NULL AND c_de12b7bf IS NULL)
        OR (c_cab1aba7 = 2 AND c_5e21ab86 IS NOT NULL AND c_cd3b81f0 IS NOT NULL AND c_55da850b IS NULL AND c_d88d48df IS NULL
               AND c_94dd9a4c IS NULL AND c_0ad78df2 IS NULL AND c_18a16e04 IS NULL AND c_de12b7bf IS NULL)
        OR (c_cab1aba7 = 3 AND c_5e21ab86 IS NOT NULL AND c_cd3b81f0 IS NOT NULL AND c_55da850b IS NOT NULL AND c_d88d48df IS NOT NULL
               AND c_94dd9a4c IS NULL AND c_0ad78df2 IS NULL AND c_18a16e04 IS NOT NULL AND c_de12b7bf IS NOT NULL
               AND c_55da850b <> c_b5390ba2 AND c_55da850b <> c_ae60e31c AND c_55da850b <> c_5e21ab86)
        OR (c_cab1aba7 = 4 AND c_5e21ab86 IS NOT NULL AND c_cd3b81f0 IS NOT NULL AND c_55da850b IS NOT NULL AND c_d88d48df IS NOT NULL AND c_5e714cfa IS NOT NULL
               AND c_94dd9a4c IS NULL AND c_0ad78df2 IS NULL AND c_18a16e04 IS NULL AND c_de12b7bf IS NULL
               AND c_55da850b <> c_b5390ba2 AND c_55da850b <> c_ae60e31c AND c_55da850b <> c_5e21ab86)
        OR (c_cab1aba7 = 5 AND c_94dd9a4c IS NOT NULL AND c_0ad78df2 IS NOT NULL AND c_4a5efe13 IS NOT NULL AND c_55da850b IS NULL AND c_d88d48df IS NULL
               AND c_18a16e04 IS NULL AND c_de12b7bf IS NULL
               AND ((c_5e21ab86 IS NULL) = (c_cd3b81f0 IS NULL))))
);
CREATE UNIQUE INDEX k_c4a3025c ON t_e4359e80 (c_18a16e04) WHERE c_18a16e04 IS NOT NULL;
CREATE INDEX k_9d699e7e ON t_e4359e80 (c_cab1aba7, c_b0c40d67);

CREATE TABLE t_80f65e15 (
    c_f322ffde uuid NOT NULL,
    c_7b449600 integer NOT NULL,
    c_73923c0a uuid NOT NULL,
    c_1545e28b uuid NOT NULL,
    c_891c773d uuid NOT NULL,
    c_05e52266 numeric(28,10) NOT NULL,
    c_124e5dd0 timestamptz NOT NULL,
    CONSTRAINT k_07d7f01a PRIMARY KEY (c_f322ffde, c_7b449600),
    CONSTRAINT k_5e826e1d FOREIGN KEY (c_f322ffde) REFERENCES t_e4359e80 (c_cceebe2b),
    CONSTRAINT k_479f5dab FOREIGN KEY (c_73923c0a) REFERENCES t_2f2a7184 (c_be51f22e),
    CONSTRAINT k_73fcd405 FOREIGN KEY (c_1545e28b, c_73923c0a) REFERENCES t_e385f7b1 (c_7e5bb70c, c_08a3bc13),
    CONSTRAINT k_d337689d FOREIGN KEY (c_891c773d, c_73923c0a) REFERENCES t_e385f7b1 (c_7e5bb70c, c_08a3bc13),
    CONSTRAINT k_88dded03 CHECK (c_7b449600 > 0 AND c_05e52266 > 0 AND c_1545e28b <> c_891c773d)
);

CREATE FUNCTION f_ec595a0c() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'tracking reassignments are never emptied as a whole'; END IF;
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'a tracking reassignment is never deleted'; END IF;
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_cab1aba7 <> 1 OR NEW.c_d8518703 <> 1 OR NEW.c_ae60e31c <> NEW.c_b5390ba2 THEN
            RAISE EXCEPTION 'a tracking reassignment starts as a draft, revision 1, last edited by its creator';
        END IF;
        PERFORM f_a26691bc(NEW.c_b0c40d67, false);
        RETURN NEW;
    END IF;
    IF NEW.c_cceebe2b <> OLD.c_cceebe2b OR NEW.c_122e5660 <> OLD.c_122e5660 OR NEW.c_b0c40d67 <> OLD.c_b0c40d67
       OR NEW.c_b5390ba2 <> OLD.c_b5390ba2 OR NEW.c_089a3b24 <> OLD.c_089a3b24 THEN
        RAISE EXCEPTION 'the identity, warehouse, date and creator of a tracking reassignment never change';
    END IF;
    IF OLD.c_cab1aba7 IN (3, 4, 5) THEN RAISE EXCEPTION 'a posted, rejected or cancelled tracking reassignment never changes'; END IF;
    IF OLD.c_cab1aba7 = 1 AND NEW.c_cab1aba7 = 1 THEN
        IF NEW.c_d8518703 <> OLD.c_d8518703 + 1 THEN RAISE EXCEPTION 'a draft edit is a counted revision'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.c_d8518703 <> OLD.c_d8518703 OR NEW.c_bdeb33a2 IS DISTINCT FROM OLD.c_bdeb33a2 OR NEW.c_d9a596de <> OLD.c_d9a596de
       OR NEW.c_ae60e31c <> OLD.c_ae60e31c OR NEW.c_7619b15e <> OLD.c_7619b15e THEN
        RAISE EXCEPTION 'only a draft edit changes the reference, the reason and the last editor';
    END IF;
    IF OLD.c_cab1aba7 = 2 AND (NEW.c_5e21ab86 IS DISTINCT FROM OLD.c_5e21ab86 OR NEW.c_cd3b81f0 IS DISTINCT FROM OLD.c_cd3b81f0) THEN
        RAISE EXCEPTION 'the submitter of a tracking reassignment never changes';
    END IF;
    IF OLD.c_cab1aba7 = 1 AND NEW.c_cab1aba7 = 2 THEN
        IF NOT EXISTS (SELECT 1 FROM t_80f65e15 l WHERE l.c_f322ffde = NEW.c_cceebe2b) THEN RAISE EXCEPTION 'a tracking reassignment needs at least one line'; END IF;
    ELSIF OLD.c_cab1aba7 = 2 AND NEW.c_cab1aba7 = 3 THEN
        PERFORM f_a26691bc(NEW.c_b0c40d67, false);
        IF EXISTS (SELECT 1 FROM t_80f65e15 l WHERE l.c_f322ffde = NEW.c_cceebe2b
                    AND ((SELECT count(*) FROM t_4c535941 e WHERE e.c_3bc56fb5 = l.c_f322ffde AND e.c_f85b9c12 = l.c_7b449600 AND e.c_32e6bf7f = 2) <> 1
                         OR (SELECT count(*) FROM t_4c535941 e WHERE e.c_3bc56fb5 = l.c_f322ffde AND e.c_f85b9c12 = l.c_7b449600 AND e.c_32e6bf7f = 1) <> 1)) THEN
            RAISE EXCEPTION 'a posted tracking reassignment has exactly one out and one in entry per line';
        END IF;
        IF NOT EXISTS (SELECT 1 FROM t_80f65e15 l WHERE l.c_f322ffde = NEW.c_cceebe2b) THEN RAISE EXCEPTION 'a tracking reassignment needs at least one line'; END IF;
    ELSIF (OLD.c_cab1aba7 = 2 AND NEW.c_cab1aba7 IN (4, 5)) OR (OLD.c_cab1aba7 = 1 AND NEW.c_cab1aba7 = 5) THEN
        IF EXISTS (SELECT 1 FROM t_4c535941 e WHERE e.c_3bc56fb5 = NEW.c_cceebe2b) THEN RAISE EXCEPTION 'a tracking reassignment with entries is posted, never rejected or cancelled'; END IF;
    ELSE
        RAISE EXCEPTION 'this change of state of a tracking reassignment is not allowed';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_7811feb2 BEFORE INSERT OR UPDATE OR DELETE ON t_e4359e80 FOR EACH ROW EXECUTE FUNCTION f_ec595a0c();
CREATE TRIGGER r_0dce3d2f BEFORE TRUNCATE ON t_e4359e80 FOR EACH STATEMENT EXECUTE FUNCTION f_ec595a0c();

CREATE FUNCTION f_1fc2f34b() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    st smallint;
    islot boolean;
    isexp boolean;
    isserial boolean;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the lines of tracking reassignments are never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'the lines of a tracking reassignment are append-only'; END IF;
    SELECT h.c_cab1aba7 INTO st FROM t_e4359e80 h WHERE h.c_cceebe2b = NEW.c_f322ffde FOR SHARE;
    IF st IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'the lines of a tracking reassignment are written while it is a draft'; END IF;
    SELECT i.c_5a28ea5e, i.c_6617f8f5, i.c_f913e227 INTO islot, isexp, isserial FROM t_2f2a7184 i WHERE i.c_be51f22e = NEW.c_73923c0a;
    IF NOT (COALESCE(islot, false) OR COALESCE(isexp, false)) THEN RAISE EXCEPTION 'a tracking reassignment moves quantity between lots of a lot or expiry item'; END IF;
    IF COALESCE(isserial, false) THEN RAISE EXCEPTION 'a tracking reassignment does not move items with the serial flag'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_f4db0f28 BEFORE INSERT OR UPDATE OR DELETE ON t_80f65e15 FOR EACH ROW EXECUTE FUNCTION f_1fc2f34b();
CREATE TRIGGER r_d6034385 BEFORE TRUNCATE ON t_80f65e15 FOR EACH STATEMENT EXECUTE FUNCTION f_1fc2f34b();

-- SAFEGUARD CHANGE (A), owner decision D-485: the two parent columns of the tracking entry table become nullable, and nothing else is relaxed.
ALTER TABLE t_4c535941 ALTER COLUMN c_f3e0bb7a DROP NOT NULL;
ALTER TABLE t_4c535941 ALTER COLUMN c_f03579cb DROP NOT NULL;

ALTER TABLE t_4c535941 ADD COLUMN c_3bc56fb5 uuid NULL;
ALTER TABLE t_4c535941 ADD COLUMN c_f85b9c12 integer NULL;
ALTER TABLE t_4c535941 ADD CONSTRAINT k_11b4507f FOREIGN KEY (c_3bc56fb5, c_f85b9c12) REFERENCES t_80f65e15 (c_f322ffde, c_7b449600);
-- EXACTLY ONE VALID PARENT (T12): the posting parent columns are both set or both null, the reassignment parent columns likewise, and exactly one of the two parents is set; a reassignment entry names no serial.
ALTER TABLE t_4c535941 ADD CONSTRAINT k_b908b6a3 CHECK (
    ((c_f3e0bb7a IS NOT NULL) = (c_f03579cb IS NOT NULL))
    AND ((c_3bc56fb5 IS NOT NULL) = (c_f85b9c12 IS NOT NULL))
    AND num_nonnulls(c_f3e0bb7a, c_3bc56fb5) = 1
    AND (c_3bc56fb5 IS NULL OR c_e5da5d67 IS NULL));
CREATE UNIQUE INDEX k_5945c98c ON t_4c535941 (c_3bc56fb5, c_f85b9c12, c_32e6bf7f) WHERE c_3bc56fb5 IS NOT NULL;

-- SAFEGUARD CHANGE (B), owner decision D-485: the guard function of the tracking entry table (created by migration 0056) is replaced. For a stock posting parent it is the old function word for word.
CREATE OR REPLACE FUNCTION f_b19bfe10() RETURNS trigger LANGUAGE plpgsql AS $$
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
    IF num_nonnulls(NEW.c_f3e0bb7a, NEW.c_3bc56fb5) <> 1 THEN RAISE EXCEPTION 'a tracking entry has exactly one parent'; END IF;
    IF NEW.c_f3e0bb7a IS NOT NULL THEN
        SELECT l.c_7a455438 INTO line_item FROM t_7eb4c679 l WHERE l.c_ecf9865c = NEW.c_f3e0bb7a AND l.c_8c33b614 = NEW.c_f03579cb;
        IF line_item IS DISTINCT FROM NEW.c_511f5f2e THEN RAISE EXCEPTION 'a tracking entry names the item of its stock posting line'; END IF;
    ELSE
        IF NEW.c_e5da5d67 IS NOT NULL THEN RAISE EXCEPTION 'a tracking reassignment moves lots only'; END IF;
        SELECT h.c_cab1aba7, h.c_122e5660, h.c_b0c40d67, h.c_cd3b81f0 INTO h_status, h_wh, h_date, h_submitted
            FROM t_e4359e80 h WHERE h.c_cceebe2b = NEW.c_3bc56fb5 FOR SHARE;
        IF h_status IS DISTINCT FROM 2 THEN RAISE EXCEPTION 'tracking reassignment entries are written only while the reassignment awaits its decision'; END IF;
        SELECT l.c_73923c0a, l.c_1545e28b, l.c_891c773d, l.c_05e52266 INTO l_item, l_from, l_to, l_qty
            FROM t_80f65e15 l WHERE l.c_f322ffde = NEW.c_3bc56fb5 AND l.c_7b449600 = NEW.c_f85b9c12;
        IF NOT FOUND THEN RAISE EXCEPTION 'a tracking entry names an existing reassignment line'; END IF;
        IF NEW.c_511f5f2e <> l_item OR NEW.c_7d803671 <> h_wh OR NEW.c_9f58e631 <> h_date OR NEW.c_6a20081e <> l_qty THEN
            RAISE EXCEPTION 'a tracking entry of a reassignment carries the item, warehouse, date and quantity of its line';
        END IF;
        IF NOT ((NEW.c_32e6bf7f = 2 AND NEW.c_c6a496d7 = l_from) OR (NEW.c_32e6bf7f = 1 AND NEW.c_c6a496d7 = l_to)) THEN
            RAISE EXCEPTION 'a tracking entry of a reassignment moves out of the source lot and into the target lot of its line';
        END IF;
        IF NEW.c_c982b601 < h_submitted THEN RAISE EXCEPTION 'a tracking reassignment entry cannot precede the submission'; END IF;
        PERFORM f_a26691bc(h_date, false);
        IF NEW.c_32e6bf7f = 2 THEN
            SELECT COALESCE((SELECT x.c_cd943300 FROM t_76504118 x WHERE x.c_7bb3da95 = l_from ORDER BY x.c_36fced6b DESC LIMIT 1), lt.c_c7d54883) INTO lot_exp
                FROM t_e385f7b1 lt WHERE lt.c_7e5bb70c = l_from;
            operative := GREATEST(h_date, (NEW.c_c982b601 AT TIME ZONE 'UTC')::date);
            IF lot_exp IS NOT NULL AND operative >= lot_exp THEN RAISE EXCEPTION 'lot_expired'; END IF;
        END IF;
    END IF;
    IF NEW.c_e5da5d67 IS NOT NULL THEN
        SELECT s.c_b4b9d6e6 INTO serial_item FROM t_fa8fc346 s WHERE s.c_70970188 = NEW.c_e5da5d67 FOR UPDATE;
        IF serial_item IS DISTINCT FROM NEW.c_511f5f2e THEN RAISE EXCEPTION 'a serial entry names the item of its serial number'; END IF;
        SELECT count(*) INTO seq_no FROM t_4c535941 c WHERE c.c_e5da5d67 = NEW.c_e5da5d67;
        NEW.c_d11aa424 := seq_no + 1;
        SELECT e.c_32e6bf7f, e.c_7d803671 INTO last_dir, last_wh FROM t_4c535941 e WHERE e.c_e5da5d67 = NEW.c_e5da5d67 ORDER BY e.c_d11aa424 DESC LIMIT 1;
        IF NEW.c_32e6bf7f = 1 AND last_dir = 1 THEN RAISE EXCEPTION 'a serial number is in stock in one warehouse only'; END IF;
        IF NEW.c_32e6bf7f = 2 AND (last_dir IS DISTINCT FROM 1 OR last_wh <> NEW.c_7d803671) THEN RAISE EXCEPTION 'a serial number leaves only the warehouse it is in'; END IF;
    END IF;
    RETURN NEW;
END;
$$;

-- Commit-time agreement of a reassignment entry with its document: the document is POSTED and the line of the entry has exactly one OUT and one IN entry (a lone entry, or entries of a document that is not posted, abort the commit).
CREATE FUNCTION f_431f72a7() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    st smallint;
    ins bigint;
    outs bigint;
BEGIN
    SELECT h.c_cab1aba7 INTO st FROM t_e4359e80 h WHERE h.c_cceebe2b = NEW.c_3bc56fb5;
    IF st IS DISTINCT FROM 3 THEN RAISE EXCEPTION 'a tracking reassignment entry exists only for a posted reassignment'; END IF;
    SELECT count(*) FILTER (WHERE e.c_32e6bf7f = 1), count(*) FILTER (WHERE e.c_32e6bf7f = 2) INTO ins, outs FROM t_4c535941 e
        WHERE e.c_3bc56fb5 = NEW.c_3bc56fb5 AND e.c_f85b9c12 = NEW.c_f85b9c12;
    IF ins <> 1 OR outs <> 1 THEN RAISE EXCEPTION 'a reassignment line has exactly one out entry and one in entry'; END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_3fe43020 AFTER INSERT ON t_4c535941 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.c_3bc56fb5 IS NOT NULL) EXECUTE FUNCTION f_431f72a7();

REVOKE ALL ON TABLE t_e4359e80 FROM PUBLIC;
REVOKE ALL ON TABLE t_80f65e15 FROM PUBLIC;
