-- Migration 0056: the tracking ledger and the per-company activation gate state (Phase 3.8C slice S2a, design docs/PHASE-3.8C-DESIGN.md sections 5.2, 6 and 11 (T1, T2, T4), plan docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md S2a and section 3 rule 4, owner decisions D-219 and D-256).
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

CREATE TABLE t_b265f640 (
    c_ce71cb07 smallint NOT NULL,
    c_b3601bc7 boolean NOT NULL DEFAULT false,
    c_a6340082 bigint NOT NULL DEFAULT 0,
    c_f2ca9129 timestamptz NULL,
    CONSTRAINT k_165eabd2 PRIMARY KEY (c_ce71cb07),
    CONSTRAINT k_e66cc704 CHECK (c_ce71cb07 = 1)
);
INSERT INTO t_b265f640 (c_ce71cb07, c_b3601bc7) VALUES (1, false);

CREATE FUNCTION f_b87c4a20() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the tracking gate state is never emptied'; END IF;
    IF TG_OP <> 'UPDATE' THEN RAISE EXCEPTION 'the tracking gate state row is permanent'; END IF;
    IF NEW.c_ce71cb07 <> OLD.c_ce71cb07 THEN RAISE EXCEPTION 'the tracking gate state row is permanent'; END IF;
    IF NEW.c_a6340082 <> OLD.c_a6340082 + 1 OR NEW.c_f2ca9129 IS NULL THEN RAISE EXCEPTION 'the tracking gate state changes only as a counted and dated revision'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_99803b02 BEFORE INSERT OR UPDATE OR DELETE ON t_b265f640 FOR EACH ROW EXECUTE FUNCTION f_b87c4a20();
CREATE TRIGGER r_6ffeed70 BEFORE TRUNCATE ON t_b265f640 FOR EACH STATEMENT EXECUTE FUNCTION f_b87c4a20();

CREATE FUNCTION f_4d4d0ac4(p_active boolean) RETURNS boolean LANGUAGE plpgsql AS $$
BEGIN
    UPDATE t_b265f640 SET c_b3601bc7 = p_active, c_a6340082 = c_a6340082 + 1, c_f2ca9129 = now() WHERE c_ce71cb07 = 1;
    RETURN p_active;
END;
$$;

CREATE TABLE t_787ef515 (
    c_b1db8c10 uuid NOT NULL,
    c_d96c839c uuid NOT NULL,
    c_51f3ce3e integer NOT NULL,
    c_d55f432b bigint NOT NULL,
    c_3b3b18a1 uuid NOT NULL,
    c_6b6115c3 varchar(50) NULL,
    c_c54f4e33 varchar(100) NULL,
    c_61cf7ba1 date NULL,
    c_48566b89 date NULL,
    c_381fe0ba numeric(28,10) NOT NULL,
    c_1846c69e timestamptz NOT NULL,
    CONSTRAINT k_09fd1cd2 PRIMARY KEY (c_b1db8c10),
    CONSTRAINT k_479db6ad FOREIGN KEY (c_d96c839c) REFERENCES t_e92d29e5 (c_9a59d13e),
    CONSTRAINT k_77ce5d09 FOREIGN KEY (c_3b3b18a1) REFERENCES t_2f2a7184 (c_be51f22e),
    CONSTRAINT k_f949df54 CHECK (c_51f3ce3e > 0 AND c_d55f432b > 0 AND c_381fe0ba > 0
        AND num_nonnulls(c_6b6115c3, c_c54f4e33) = 1
        AND (c_6b6115c3 IS NULL OR (c_6b6115c3 = upper(btrim(c_6b6115c3)) AND char_length(c_6b6115c3) >= 1))
        AND (c_c54f4e33 IS NULL OR (c_c54f4e33 = upper(btrim(c_c54f4e33)) AND char_length(c_c54f4e33) >= 1
             AND c_381fe0ba = 1 AND c_61cf7ba1 IS NULL))
        AND (c_61cf7ba1 IS NULL OR c_48566b89 IS NULL OR c_61cf7ba1 <= c_48566b89))
);
CREATE UNIQUE INDEX k_5d3c41a4 ON t_787ef515 (c_d96c839c, c_51f3ce3e, c_d55f432b, c_6b6115c3) WHERE c_6b6115c3 IS NOT NULL;
CREATE UNIQUE INDEX k_07ae5aeb ON t_787ef515 (c_d96c839c, c_d55f432b, c_3b3b18a1, c_c54f4e33) WHERE c_c54f4e33 IS NOT NULL;
CREATE INDEX k_ccc2d2e0 ON t_787ef515 (c_d96c839c, c_d55f432b, c_51f3ce3e);

CREATE FUNCTION f_3a580659() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    st smallint;
    line_item uuid;
    islot boolean;
    isserial boolean;
    isexp boolean;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the tracking details of document lines are never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'the tracking details of a document revision are append-only'; END IF;
    SELECT d.c_3fc0f063 INTO st FROM t_e92d29e5 d WHERE d.c_9a59d13e = NEW.c_d96c839c;
    IF st IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'tracking details are written only while the stock document is a draft'; END IF;
    SELECT l.c_2ca8e448 INTO line_item FROM t_53dfc3d8 l WHERE l.c_15325713 = NEW.c_d96c839c AND l.c_f7be759d = NEW.c_51f3ce3e;
    IF line_item IS DISTINCT FROM NEW.c_3b3b18a1 THEN RAISE EXCEPTION 'tracking details name the item of their document line'; END IF;
    SELECT i.c_5a28ea5e, i.c_f913e227, i.c_6617f8f5 INTO islot, isserial, isexp FROM t_2f2a7184 i WHERE i.c_be51f22e = NEW.c_3b3b18a1;
    IF NEW.c_6b6115c3 IS NOT NULL AND NOT (COALESCE(islot, false) OR COALESCE(isexp, false)) THEN RAISE EXCEPTION 'a lot detail belongs to an item with the lot or the expiry flag'; END IF;
    IF NEW.c_c54f4e33 IS NOT NULL AND NOT COALESCE(isserial, false) THEN RAISE EXCEPTION 'a serial detail belongs to an item with the serial flag'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_b8e7b003 BEFORE INSERT OR UPDATE OR DELETE ON t_787ef515 FOR EACH ROW EXECUTE FUNCTION f_3a580659();
CREATE TRIGGER r_3cd59dd5 BEFORE TRUNCATE ON t_787ef515 FOR EACH STATEMENT EXECUTE FUNCTION f_3a580659();

CREATE TABLE t_4c535941 (
    c_39e088ce bigint GENERATED ALWAYS AS IDENTITY NOT NULL,
    c_f3e0bb7a uuid NOT NULL,
    c_f03579cb integer NOT NULL,
    c_511f5f2e uuid NOT NULL,
    c_7d803671 uuid NOT NULL,
    c_c6a496d7 uuid NULL,
    c_e5da5d67 uuid NULL,
    c_d11aa424 integer NULL,
    c_32e6bf7f smallint NOT NULL,
    c_6a20081e numeric(28,10) NOT NULL,
    c_9f58e631 date NOT NULL,
    c_c982b601 timestamptz NOT NULL,
    CONSTRAINT k_0152b001 PRIMARY KEY (c_39e088ce),
    CONSTRAINT k_56fe9781 FOREIGN KEY (c_f3e0bb7a, c_f03579cb) REFERENCES t_7eb4c679 (c_ecf9865c, c_8c33b614),
    CONSTRAINT k_1f72d51a FOREIGN KEY (c_511f5f2e) REFERENCES t_2f2a7184 (c_be51f22e),
    CONSTRAINT k_9111c240 FOREIGN KEY (c_7d803671) REFERENCES t_d2006f04 (c_a9f73cc2),
    CONSTRAINT k_30b9db1d FOREIGN KEY (c_c6a496d7, c_511f5f2e) REFERENCES t_e385f7b1 (c_7e5bb70c, c_08a3bc13),
    CONSTRAINT k_c95c7a91 FOREIGN KEY (c_e5da5d67) REFERENCES t_fa8fc346 (c_70970188),
    CONSTRAINT k_631a6fff CHECK (c_32e6bf7f IN (1, 2) AND c_6a20081e > 0
        AND num_nonnulls(c_c6a496d7, c_e5da5d67) = 1
        AND (c_e5da5d67 IS NULL OR c_6a20081e = 1)
        AND ((c_e5da5d67 IS NULL) = (c_d11aa424 IS NULL)))
);
CREATE UNIQUE INDEX k_c4769683 ON t_4c535941 (c_e5da5d67, c_d11aa424) WHERE c_e5da5d67 IS NOT NULL;
CREATE INDEX k_f50b3262 ON t_4c535941 (c_511f5f2e, c_7d803671, c_c6a496d7);
CREATE INDEX k_8b0f3b41 ON t_4c535941 (c_e5da5d67, c_39e088ce);
CREATE INDEX k_e234a72e ON t_4c535941 (c_f3e0bb7a, c_f03579cb);

CREATE TABLE t_5c3b7820 (
    c_e8ae0d0a uuid NOT NULL,
    c_23ca1b14 uuid NOT NULL,
    c_ee783820 uuid NOT NULL,
    c_656dcd93 numeric(28,10) NOT NULL,
    c_a7116e0e timestamptz NOT NULL,
    CONSTRAINT k_9af2fdf7 PRIMARY KEY (c_e8ae0d0a, c_23ca1b14, c_ee783820),
    CONSTRAINT k_0a8b3aa9 FOREIGN KEY (c_ee783820, c_e8ae0d0a) REFERENCES t_e385f7b1 (c_7e5bb70c, c_08a3bc13),
    CONSTRAINT k_00be8b45 FOREIGN KEY (c_23ca1b14) REFERENCES t_d2006f04 (c_a9f73cc2),
    CONSTRAINT k_ba4a6d46 CHECK (c_656dcd93 >= 0)
);

CREATE FUNCTION f_b19bfe10() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    line_item uuid;
    serial_item uuid;
    last_dir smallint;
    last_wh uuid;
    seq_no integer;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the tracking ledger is never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'tracking ledger entries are append-only'; END IF;
    SELECT l.c_7a455438 INTO line_item FROM t_7eb4c679 l WHERE l.c_ecf9865c = NEW.c_f3e0bb7a AND l.c_8c33b614 = NEW.c_f03579cb;
    IF line_item IS DISTINCT FROM NEW.c_511f5f2e THEN RAISE EXCEPTION 'a tracking entry names the item of its stock posting line'; END IF;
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
CREATE TRIGGER r_ba455789 BEFORE INSERT OR UPDATE OR DELETE ON t_4c535941 FOR EACH ROW EXECUTE FUNCTION f_b19bfe10();
CREATE TRIGGER r_29712c62 BEFORE TRUNCATE ON t_4c535941 FOR EACH STATEMENT EXECUTE FUNCTION f_b19bfe10();

-- Commit-time agreement of a lot balance with its entries and of a serial state with its latest entry, checked from the entry side, the balance side and the serial side (a change on one side without the other aborts).
CREATE FUNCTION f_ea7bc378() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    cur numeric;
    total numeric;
    ss smallint;
    sw uuid;
    ld smallint;
    lw uuid;
BEGIN
    IF NEW.c_e5da5d67 IS NOT NULL THEN
        SELECT s.c_95fa87bd, s.c_18919009 INTO ss, sw FROM t_fa8fc346 s WHERE s.c_70970188 = NEW.c_e5da5d67;
        SELECT e.c_32e6bf7f, e.c_7d803671 INTO ld, lw FROM t_4c535941 e WHERE e.c_e5da5d67 = NEW.c_e5da5d67 ORDER BY e.c_d11aa424 DESC LIMIT 1;
        IF NOT COALESCE((ld = 1 AND ss = 1 AND sw = lw) OR (ld = 2 AND ss = 2 AND sw IS NULL), false) THEN RAISE EXCEPTION 'the state and warehouse of a serial number follow its latest tracking entry'; END IF;
    ELSE
        SELECT b.c_656dcd93 INTO cur FROM t_5c3b7820 b
            WHERE b.c_e8ae0d0a = NEW.c_511f5f2e AND b.c_23ca1b14 = NEW.c_7d803671 AND b.c_ee783820 = NEW.c_c6a496d7;
        IF NOT FOUND THEN RAISE EXCEPTION 'a lot entry needs its tracking balance row'; END IF;
        SELECT COALESCE(SUM(CASE e.c_32e6bf7f WHEN 1 THEN e.c_6a20081e ELSE -e.c_6a20081e END), 0) INTO total FROM t_4c535941 e
            WHERE e.c_511f5f2e = NEW.c_511f5f2e AND e.c_7d803671 = NEW.c_7d803671 AND e.c_c6a496d7 = NEW.c_c6a496d7;
        IF cur <> total THEN RAISE EXCEPTION 'the tracking balance of a lot equals the sum of its entries'; END IF;
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_666b9ad9 AFTER INSERT ON t_4c535941 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_ea7bc378();

CREATE FUNCTION f_3e63c8f1() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'tracking balances are never emptied as a whole'; END IF;
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'a tracking balance is never deleted'; END IF;
    IF TG_OP = 'UPDATE' AND (NEW.c_e8ae0d0a <> OLD.c_e8ae0d0a OR NEW.c_23ca1b14 <> OLD.c_23ca1b14 OR NEW.c_ee783820 <> OLD.c_ee783820) THEN
        RAISE EXCEPTION 'only the quantity of a tracking balance can change';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_ea1df7fc BEFORE INSERT OR UPDATE OR DELETE ON t_5c3b7820 FOR EACH ROW EXECUTE FUNCTION f_3e63c8f1();
CREATE TRIGGER r_7fc1d403 BEFORE TRUNCATE ON t_5c3b7820 FOR EACH STATEMENT EXECUTE FUNCTION f_3e63c8f1();

CREATE FUNCTION f_87e0e1a7() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    cur numeric;
    total numeric;
BEGIN
    SELECT b.c_656dcd93 INTO cur FROM t_5c3b7820 b
        WHERE b.c_e8ae0d0a = NEW.c_e8ae0d0a AND b.c_23ca1b14 = NEW.c_23ca1b14 AND b.c_ee783820 = NEW.c_ee783820;
    SELECT COALESCE(SUM(CASE e.c_32e6bf7f WHEN 1 THEN e.c_6a20081e ELSE -e.c_6a20081e END), 0) INTO total FROM t_4c535941 e
        WHERE e.c_511f5f2e = NEW.c_e8ae0d0a AND e.c_7d803671 = NEW.c_23ca1b14 AND e.c_c6a496d7 = NEW.c_ee783820;
    IF cur <> total THEN RAISE EXCEPTION 'a tracking balance changes only together with its entries'; END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_560307c2 AFTER INSERT OR UPDATE ON t_5c3b7820 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_87e0e1a7();

-- Two NEW triggers (one new function) on the serial register of migration 0054 (its own function and triggers are untouched): a serial row, new (INSERT) or changed (UPDATE of its state or warehouse), agrees at commit with its latest tracking entry, so a serial is never registered in stock without an IN entry for that warehouse and its state changes only together with an entry.
CREATE FUNCTION f_0277ac4e() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    ss smallint;
    sw uuid;
    ld smallint;
    lw uuid;
BEGIN
    SELECT s.c_95fa87bd, s.c_18919009 INTO ss, sw FROM t_fa8fc346 s WHERE s.c_70970188 = NEW.c_70970188;
    SELECT e.c_32e6bf7f, e.c_7d803671 INTO ld, lw FROM t_4c535941 e WHERE e.c_e5da5d67 = NEW.c_70970188 ORDER BY e.c_d11aa424 DESC LIMIT 1;
    IF NOT COALESCE((ld = 1 AND ss = 1 AND sw = lw) OR (ld = 2 AND ss = 2 AND sw IS NULL), false) THEN RAISE EXCEPTION 'a serial number is registered in stock, or changes its state, only together with a tracking entry'; END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_a02daf9f AFTER UPDATE ON t_fa8fc346 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
    WHEN (OLD.c_95fa87bd IS DISTINCT FROM NEW.c_95fa87bd OR OLD.c_18919009 IS DISTINCT FROM NEW.c_18919009) EXECUTE FUNCTION f_0277ac4e();
CREATE CONSTRAINT TRIGGER r_8a3896b8 AFTER INSERT ON t_fa8fc346 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_0277ac4e();

REVOKE ALL ON TABLE t_b265f640 FROM PUBLIC;
REVOKE ALL ON TABLE t_787ef515 FROM PUBLIC;
REVOKE ALL ON TABLE t_4c535941 FROM PUBLIC;
REVOKE ALL ON TABLE t_5c3b7820 FROM PUBLIC;
