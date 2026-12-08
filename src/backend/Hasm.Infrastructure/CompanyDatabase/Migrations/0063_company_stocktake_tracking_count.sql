-- Migration 0063: the per-lot and per-serial COUNT rows of a stocktake line (Phase 3.8C slice S4a, CQ-14, plan docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md S4a, owner decision D-490 (OQ-2 option (b)), agent decision D-491).
-- Forward-only and ADDITIVE: ONE new table with its structural guards (three new functions, four new triggers; ONE of the triggers is a new deferred check ON the stocktake line table of migration 0018, whose own function, triggers, constraints and columns stay untouched). No existing function, trigger, constraint, table or row is replaced, dropped, read for change or modified; nothing is seeded or
-- backfilled; no ALTER of any earlier table; no grant here (grants are outside the migration, see CompanyRuntimePrivileges); no migration-guard allowlist entry is needed. Opaque physical names (D-029) generated deterministically by
-- tools/schema/company-0063-stocktake-tracking-count.cjs (logical dictionary: CompanySchema.StocktakeTrackingCount.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: the physical count of a tracked item of a stocktake sheet, entered PER LOT or PER SERIAL (CQ-14): one row names a REGISTERED lot or serial (by its register id) or a lot or serial NOT YET REGISTERED (by its normalised code
-- with its dates, the surplus case: the register row of such a lot is created only by the stock adjustment that books it, S1b source rule, and nothing here creates one) and carries the counted quantity and the BOOK quantity the service read
-- from the tracking ledger as of the count date (a snapshot like the line's own, 0 for an unregistered lot or serial). The variance of a row is counted minus book and is DERIVED, never stored. Only the NET variance of the item and warehouse
-- is ever booked (costing path unchanged); the per-lot differences that net out are moved by a tracking reassignment (S4b). THIS TABLE HAS NO COST, JOURNAL OR STOCK EFFECT.
--
-- WHAT THE GUARD REFUSES, FOR EVERY WRITER (raw SQL and the owner connection included): any UPDATE and TRUNCATE; an INSERT or DELETE while the stocktake is not a DRAFT (the same rule as the lines of migration 0018, a submitted, approved,
-- rejected or cancelled sheet never changes: a draft save replaces the rows, like it replaces the lines); a row whose item is not the item of its line; a serial row for an item without the serial flag and a lot row for a serial item or an item
-- without the lot or expiry flag; a serial row whose registered serial belongs to another item; a code row whose lot or serial is already REGISTERED for the item (it is counted by its register id). A deferred check at commit requires that the
-- rows of a line add up EXACTLY to the counted base quantity of the line. The runtime role holds SELECT and INSERT and DELETE on the table, never UPDATE or TRUNCATE (see CompanyRuntimePrivileges). NOTHING WRITES this table unless the per-company
-- tracking gate is ON: production behaviour is unchanged.

CREATE TABLE t_107c5322 (
    c_2707bf6f uuid NOT NULL,
    c_7cc71ae2 integer NOT NULL,
    c_93993905 integer NOT NULL,
    c_dd2cc17e uuid NOT NULL,
    c_602eff4e uuid NULL,
    c_2b29ac85 uuid NULL,
    c_4cb9f244 varchar(50) NULL,
    c_768768a8 varchar(100) NULL,
    c_2b425dc5 date NULL,
    c_de50fe80 date NULL,
    c_5dd5426c numeric(28,10) NOT NULL,
    c_14fae4f3 numeric(28,10) NOT NULL,
    CONSTRAINT k_bd132b7a PRIMARY KEY (c_2707bf6f, c_7cc71ae2, c_93993905),
    CONSTRAINT k_e9cba5b6 FOREIGN KEY (c_2707bf6f, c_7cc71ae2) REFERENCES t_d1e0ca90 (c_f16a23dd, c_1cb4b07f),
    CONSTRAINT k_55798bbc FOREIGN KEY (c_dd2cc17e) REFERENCES t_2f2a7184 (c_be51f22e),
    CONSTRAINT k_71eebb97 FOREIGN KEY (c_602eff4e, c_dd2cc17e) REFERENCES t_e385f7b1 (c_7e5bb70c, c_08a3bc13),
    CONSTRAINT k_78678b89 FOREIGN KEY (c_2b29ac85) REFERENCES t_fa8fc346 (c_70970188),
    CONSTRAINT k_ced127ab CHECK (c_93993905 > 0
        AND num_nonnulls(c_602eff4e, c_2b29ac85, c_4cb9f244, c_768768a8) = 1
        AND c_5dd5426c >= 0 AND c_14fae4f3 >= 0
        AND ((c_2b29ac85 IS NULL AND c_768768a8 IS NULL) OR (c_5dd5426c IN (0, 1) AND c_14fae4f3 IN (0, 1)))
        AND (c_4cb9f244 IS NULL OR (c_4cb9f244 = upper(btrim(c_4cb9f244)) AND char_length(c_4cb9f244) >= 1))
        AND (c_768768a8 IS NULL OR (c_768768a8 = upper(btrim(c_768768a8)) AND char_length(c_768768a8) >= 1))
        AND ((c_4cb9f244 IS NULL AND c_768768a8 IS NULL) OR c_14fae4f3 = 0)
        AND (c_2b425dc5 IS NULL OR c_4cb9f244 IS NOT NULL)
        AND (c_de50fe80 IS NULL OR c_4cb9f244 IS NOT NULL OR c_768768a8 IS NOT NULL)
        AND (c_2b425dc5 IS NULL OR c_de50fe80 IS NULL OR c_2b425dc5 <= c_de50fe80))
);
CREATE UNIQUE INDEX k_173c908f ON t_107c5322 (c_2707bf6f, c_7cc71ae2, c_602eff4e) WHERE c_602eff4e IS NOT NULL;
CREATE UNIQUE INDEX k_71b7235d ON t_107c5322 (c_2707bf6f, c_7cc71ae2, c_2b29ac85) WHERE c_2b29ac85 IS NOT NULL;
CREATE UNIQUE INDEX k_b9e7db2c ON t_107c5322 (c_2707bf6f, c_7cc71ae2, c_4cb9f244) WHERE c_4cb9f244 IS NOT NULL;
CREATE UNIQUE INDEX k_abd494e9 ON t_107c5322 (c_2707bf6f, c_7cc71ae2, c_768768a8) WHERE c_768768a8 IS NOT NULL;

CREATE FUNCTION f_b8beaa69() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    st smallint;
    line_item uuid;
    islot boolean;
    isexp boolean;
    isserial boolean;
    reg_item uuid;
    next_row integer;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the tracking counts of stocktakes are never emptied as a whole'; END IF;
    IF TG_OP = 'UPDATE' THEN RAISE EXCEPTION 'a tracking count row is never changed (a draft save replaces the rows)'; END IF;
    IF TG_OP = 'DELETE' THEN
        SELECT s.c_941ef8c3 INTO st FROM t_994f8458 s WHERE s.c_2ac20938 = OLD.c_2707bf6f FOR SHARE;
        IF st IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'the tracking counts of a stocktake that is not a draft cannot change'; END IF;
        -- the same lock, in the same order (stocktake, then line), as an insert: a delete of rows and a concurrent update of the line plus an insert serialise (no write skew on the sum)
        PERFORM 1 FROM t_d1e0ca90 l WHERE l.c_f16a23dd = OLD.c_2707bf6f AND l.c_1cb4b07f = OLD.c_7cc71ae2 FOR NO KEY UPDATE;
        RETURN OLD;
    END IF;
    SELECT s.c_941ef8c3 INTO st FROM t_994f8458 s WHERE s.c_2ac20938 = NEW.c_2707bf6f FOR SHARE;
    IF st IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'the tracking counts of a stocktake that is not a draft cannot change'; END IF;
    SELECT l.c_0ee93266 INTO line_item FROM t_d1e0ca90 l WHERE l.c_f16a23dd = NEW.c_2707bf6f AND l.c_1cb4b07f = NEW.c_7cc71ae2 FOR NO KEY UPDATE;
    IF line_item IS DISTINCT FROM NEW.c_dd2cc17e THEN RAISE EXCEPTION 'a tracking count row names the item of its stocktake line'; END IF;
    SELECT i.c_5a28ea5e, i.c_6617f8f5, i.c_f913e227 INTO islot, isexp, isserial FROM t_2f2a7184 i WHERE i.c_be51f22e = NEW.c_dd2cc17e;
    IF NEW.c_2b29ac85 IS NOT NULL OR NEW.c_768768a8 IS NOT NULL THEN
        IF NOT COALESCE(isserial, false) THEN RAISE EXCEPTION 'a serial count row needs an item with the serial flag'; END IF;
    ELSE
        IF COALESCE(isserial, false) OR NOT (COALESCE(islot, false) OR COALESCE(isexp, false)) THEN RAISE EXCEPTION 'a lot count row needs a lot or expiry item without the serial flag'; END IF;
    END IF;
    IF NEW.c_2b29ac85 IS NOT NULL THEN
        SELECT s2.c_b4b9d6e6 INTO reg_item FROM t_fa8fc346 s2 WHERE s2.c_70970188 = NEW.c_2b29ac85;
        IF reg_item IS DISTINCT FROM NEW.c_dd2cc17e THEN RAISE EXCEPTION 'a serial count row names a serial number of its item'; END IF;
    END IF;
    IF NEW.c_4cb9f244 IS NOT NULL AND EXISTS (SELECT 1 FROM t_e385f7b1 t WHERE t.c_08a3bc13 = NEW.c_dd2cc17e AND t.c_37e54410 = NEW.c_4cb9f244) THEN
        RAISE EXCEPTION 'a registered lot is counted by its register id';
    END IF;
    IF NEW.c_768768a8 IS NOT NULL AND EXISTS (SELECT 1 FROM t_fa8fc346 t WHERE t.c_b4b9d6e6 = NEW.c_dd2cc17e AND t.c_d8173537 = NEW.c_768768a8) THEN
        RAISE EXCEPTION 'a registered serial number is counted by its register id';
    END IF;
    -- the row number is assigned HERE (no caller-controlled ordering): the next free number of the line, whatever the writer supplied
    SELECT COALESCE(max(c.c_93993905), 0) + 1 INTO next_row FROM t_107c5322 c
        WHERE c.c_2707bf6f = NEW.c_2707bf6f AND c.c_7cc71ae2 = NEW.c_7cc71ae2;
    NEW.c_93993905 := next_row;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_a53dd27c BEFORE INSERT OR UPDATE OR DELETE ON t_107c5322 FOR EACH ROW EXECUTE FUNCTION f_b8beaa69();
CREATE TRIGGER r_af1df7d9 BEFORE TRUNCATE ON t_107c5322 FOR EACH STATEMENT EXECUTE FUNCTION f_b8beaa69();

-- Commit-time agreement of the rows of a line with the counted base quantity of the line: when a line has rows, they add up EXACTLY to its counted base quantity (checked after every insert AND delete of a row, so a changed or removed row aborts the commit).
CREATE FUNCTION f_9c79a965() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    st uuid;
    ln integer;
    counted numeric;
    total numeric;
    n bigint;
BEGIN
    IF TG_OP = 'DELETE' THEN st := OLD.c_2707bf6f; ln := OLD.c_7cc71ae2;
    ELSE st := NEW.c_2707bf6f; ln := NEW.c_7cc71ae2; END IF;
    SELECT l.c_48580491 INTO counted FROM t_d1e0ca90 l WHERE l.c_f16a23dd = st AND l.c_1cb4b07f = ln;
    IF NOT FOUND THEN RETURN NULL; END IF;
    SELECT COALESCE(SUM(c.c_5dd5426c), 0), count(*) INTO total, n FROM t_107c5322 c
        WHERE c.c_2707bf6f = st AND c.c_7cc71ae2 = ln;
    IF n > 0 AND counted IS DISTINCT FROM total THEN RAISE EXCEPTION 'the per-lot and per-serial counts of a line add up exactly to its counted base quantity'; END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_c08811a8 AFTER INSERT OR DELETE ON t_107c5322 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_9c79a965();

-- The same invariants from the LINE side (a draft line can still be updated): when a line has count rows, a change of its counted base quantity or of its item must keep (at commit) the rows adding up EXACTLY to the counted base quantity and naming the item of the line.
-- One NEW function and one NEW trigger ON the stocktake line table of migration 0018; its own function, triggers, constraints and columns are untouched.
CREATE FUNCTION f_ef70823d() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    cur_item uuid;
    cur_counted numeric;
    total numeric;
    n bigint;
    other bigint;
BEGIN
    -- the line as it is NOW, at commit (a line updated and updated back within one transaction is judged by its final state, never by the intermediate version of this event)
    SELECT l.c_0ee93266, l.c_48580491 INTO cur_item, cur_counted FROM t_d1e0ca90 l
        WHERE l.c_f16a23dd = NEW.c_f16a23dd AND l.c_1cb4b07f = NEW.c_1cb4b07f;
    IF NOT FOUND THEN RETURN NULL; END IF;
    SELECT COALESCE(SUM(c.c_5dd5426c), 0), count(*), count(*) FILTER (WHERE c.c_dd2cc17e <> cur_item) INTO total, n, other
        FROM t_107c5322 c WHERE c.c_2707bf6f = NEW.c_f16a23dd AND c.c_7cc71ae2 = NEW.c_1cb4b07f;
    IF n > 0 AND other > 0 THEN RAISE EXCEPTION 'a tracking count row names the item of its stocktake line'; END IF;
    IF n > 0 AND cur_counted IS DISTINCT FROM total THEN RAISE EXCEPTION 'the per-lot and per-serial counts of a line add up exactly to its counted base quantity'; END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_e4dfce62 AFTER UPDATE OF c_0ee93266, c_48580491 ON t_d1e0ca90 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_ef70823d();

REVOKE ALL ON TABLE t_107c5322 FROM PUBLIC;
