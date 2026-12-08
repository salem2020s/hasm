-- Migration 0059: the privileged expiry correction register (Phase 3.8C slice S3b, plan docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md S3b, design docs/PHASE-3.8C-DESIGN.md 5.3, owner decisions D-219 and D-256 (CQ-5, CQ-17), decision D-483).
-- Forward-only and ADDITIVE: ONE new table with its structural guard (one new function, two new triggers and two unique indexes on the NEW table). No existing function, trigger, constraint, table or row is replaced, dropped, read for change or
-- modified: the lot register and the serial register of migration 0054 stay byte-identical and the lot register stays APPEND-ONLY (its guard refuses every UPDATE, D-452); nothing is seeded or backfilled.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0059-expiry-correction.cjs (logical dictionary: CompanySchema.ExpiryCorrection.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: the ONE allowed change of an expiry date (CQ-5 as interpreted by the owner: no override of any kind, only a privileged, reasoned, audited correction). The expiry date stored in the lot and serial registers
-- NEVER changes. A correction is a NEW APPEND-ONLY ROW naming the lot OR the serial, the date that was effective when it was made and the new date, a mandatory reason and the user. The EFFECTIVE expiry of a lot or serial is the
-- new date of its latest correction (highest sequence number) and otherwise the register date; every expiry decision (the refusal of an expired dispatch, the receipt of an existing lot) reads the effective date.
-- The history is never rewritten: every correction stays, so the register date, every intermediate date and the final one can be listed.
--
-- WHAT THE GUARD REFUSES, FOR EVERY WRITER (raw SQL included): any UPDATE, DELETE and TRUNCATE (append-only); a correction of an item without the expiry flag; a lot or serial that does not exist or belongs to another item; a
-- lot or serial that has no expiry date to correct; an old date that is not the date effective at that moment (a lost update or a repeated correction); a new date before the manufacturing date of the lot. Corrections of one
-- target form a CHAIN: the guard sets the previous-correction column itself (the sequence number of the correction that was latest when this one was made, none for the first) and a UNIQUE index per target on that column lets exactly one of
-- two concurrent corrections of the same target commit (the second waits for the first and then fails the unique index, which the service reports as expiry_correction_stale). No advisory lock and no table lock is used: the runtime role
-- holds neither the privilege to lock the table nor to update the registers. The table itself refuses an old date equal to the new date, a row that names both or neither of lot and serial,
-- and a reason that is empty, not trimmed or longer than 500 characters. The reason and the user are mandatory; the audit event (old and new date) is written by the service in the same transaction.
-- The runtime role holds SELECT and INSERT only (grants are outside the migration, see CompanyRuntimePrivileges), never UPDATE, DELETE or TRUNCATE.

CREATE TABLE t_76504118 (
    c_26351169 uuid NOT NULL,
    c_36fced6b bigint GENERATED ALWAYS AS IDENTITY,
    c_6d24161f bigint NULL,
    c_a4ef09e9 uuid NOT NULL,
    c_7bb3da95 uuid NULL,
    c_b3a53ad2 uuid NULL,
    c_5fa4a152 date NOT NULL,
    c_cd943300 date NOT NULL,
    c_a92ac82c varchar(500) NOT NULL,
    c_3fe478e3 uuid NOT NULL,
    c_19f3eca4 timestamptz NOT NULL,
    CONSTRAINT k_93a09ddc PRIMARY KEY (c_26351169),
    CONSTRAINT k_595fbf4c UNIQUE (c_36fced6b),
    CONSTRAINT k_03fa2684 FOREIGN KEY (c_a4ef09e9) REFERENCES t_2f2a7184 (c_be51f22e),
    CONSTRAINT k_f70cfdda FOREIGN KEY (c_7bb3da95, c_a4ef09e9) REFERENCES t_e385f7b1 (c_7e5bb70c, c_08a3bc13),
    CONSTRAINT k_31d9fe21 FOREIGN KEY (c_b3a53ad2) REFERENCES t_fa8fc346 (c_70970188),
    CONSTRAINT k_baf027a9 CHECK (num_nonnulls(c_7bb3da95, c_b3a53ad2) = 1
        AND c_5fa4a152 <> c_cd943300
        AND c_a92ac82c = btrim(c_a92ac82c) AND char_length(c_a92ac82c) >= 1)
);
CREATE INDEX k_0a954f93 ON t_76504118 (c_7bb3da95, c_36fced6b);
CREATE INDEX k_b08196af ON t_76504118 (c_b3a53ad2, c_36fced6b);
CREATE UNIQUE INDEX k_497ec333 ON t_76504118 (c_7bb3da95, COALESCE(c_6d24161f, 0)) WHERE c_7bb3da95 IS NOT NULL;
CREATE UNIQUE INDEX k_31e838cb ON t_76504118 (c_b3a53ad2, COALESCE(c_6d24161f, 0)) WHERE c_b3a53ad2 IS NOT NULL;

CREATE FUNCTION f_f2170f4b() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    isexp boolean;
    reg_item uuid;
    reg_exp date;
    reg_mfg date;
    current_exp date;
    prev_seq bigint;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the expiry correction register is never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'the expiry correction register is append-only'; END IF;
    SELECT i.c_6617f8f5 INTO isexp FROM t_2f2a7184 i WHERE i.c_be51f22e = NEW.c_a4ef09e9;
    IF NOT COALESCE(isexp, false) THEN RAISE EXCEPTION 'expiry_correction_item_not_expiry'; END IF;
    IF NEW.c_7bb3da95 IS NOT NULL THEN
        SELECT l.c_08a3bc13, l.c_c7d54883, l.c_da62e78a INTO reg_item, reg_exp, reg_mfg FROM t_e385f7b1 l WHERE l.c_7e5bb70c = NEW.c_7bb3da95;
        IF NOT FOUND OR reg_item <> NEW.c_a4ef09e9 THEN RAISE EXCEPTION 'expiry_correction_target_mismatch'; END IF;
        SELECT c.c_36fced6b, c.c_cd943300 INTO prev_seq, current_exp FROM t_76504118 c WHERE c.c_7bb3da95 = NEW.c_7bb3da95 ORDER BY c.c_36fced6b DESC LIMIT 1;
    ELSE
        SELECT s.c_b4b9d6e6, s.c_49e7e7a8 INTO reg_item, reg_exp FROM t_fa8fc346 s WHERE s.c_70970188 = NEW.c_b3a53ad2;
        IF NOT FOUND OR reg_item <> NEW.c_a4ef09e9 THEN RAISE EXCEPTION 'expiry_correction_target_mismatch'; END IF;
        SELECT c.c_36fced6b, c.c_cd943300 INTO prev_seq, current_exp FROM t_76504118 c WHERE c.c_b3a53ad2 = NEW.c_b3a53ad2 ORDER BY c.c_36fced6b DESC LIMIT 1;
    END IF;
    IF reg_exp IS NULL THEN RAISE EXCEPTION 'expiry_correction_no_expiry'; END IF;
    IF NEW.c_5fa4a152 <> COALESCE(current_exp, reg_exp) THEN RAISE EXCEPTION 'expiry_correction_stale'; END IF;
    IF reg_mfg IS NOT NULL AND NEW.c_cd943300 < reg_mfg THEN RAISE EXCEPTION 'expiry_correction_before_manufacture'; END IF;
    NEW.c_6d24161f := prev_seq;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_03b0b568 BEFORE INSERT OR UPDATE OR DELETE ON t_76504118 FOR EACH ROW EXECUTE FUNCTION f_f2170f4b();
CREATE TRIGGER r_df9f5d40 BEFORE TRUNCATE ON t_76504118 FOR EACH STATEMENT EXECUTE FUNCTION f_f2170f4b();
