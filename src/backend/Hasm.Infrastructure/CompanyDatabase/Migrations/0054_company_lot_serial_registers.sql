-- Migration 0054: the lot and serial registers and the item tracking flag trigger (Phase 3.8C slice S1b, design docs/PHASE-3.8C-DESIGN.md sections 5.1, 6 and 11 (T2, T6, T9, T10), owner decisions D-219 and D-256, record D-452).
-- Forward-only and ADDITIVE: TWO new tables with their structural guards and ONE new BEFORE INSERT OR UPDATE trigger on the item table (a NEW function). No existing function, trigger, constraint, table or row is replaced, dropped, read for
-- change or modified (the trigger of migration 0020 on the item table stays and keeps its own refusal); nothing is seeded or backfilled. NOTHING WRITES to the registers yet: the posting of tracked items stays refused by the services
-- (tracked_item_not_supported_yet) until slice S2, so production behaviour is unchanged. Opaque physical names (D-029) generated deterministically by tools/schema/company-0054-lot-serial-registers.cjs
-- (logical dictionary: CompanySchema.LotSerialRegisters.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (1): the LOT REGISTER, one row per item and lot code for the whole company (CQ-2: the lot keeps its identity across warehouses), and the SERIAL REGISTER, one row per item and serial number for ALL TIME (CQ-1: a serial that has
-- left is never accepted as a new unit again). Both carry the source that first registered the lot or serial: exactly ONE of a stock document (a receipt) or a stock adjustment (a stocktake surplus, which posts without a stock document); at most one is enforced by the table CHECK, and exactly one by the INSERT guard of each register (a function, so a further source needs an approved function replacement). Whether a tracking reassignment (CQ-14 a) may introduce a NEW lot or serial is an OPEN question for slice S3 and is not decided here. A lot belongs to an item with the lot flag or the expiry flag (CQ-8: an expiry-only item is tracked by expiry batches, lots whose code
-- is the date); a serial belongs to an item with the serial flag; an item with the expiry flag needs an expiry date on its lot or serial; the manufacturing date is not after the expiry date. A serial may belong to a lot of the SAME item
-- (composite foreign key). A serial is in stock in exactly one warehouse (state 1 with a warehouse) or out (state 2 without); the only change a serial row ever allows is that state with its warehouse, written by the tracking ledger of
-- slice S2 (the runtime role is granted no UPDATE before that slice). Lot rows are append-only. Codes are stored normalised (trimmed, upper case, 1 to 50 and 1 to 100 characters).
-- Every row is refused DELETE and TRUNCATE; the lot register is refused every UPDATE.
--
-- WHAT THIS IS (2): the ITEM TRACKING FLAG TRIGGER (T6, T10), enforced for every writer including raw SQL (the services enforce the same rules first and map them to stable codes). It fires only when a tracking flag (lot, serial,
-- expiry) changes or a serial item is written. (a) A serial item needs a base unit without decimals; checked when the item is created, when the serial flag switches on or when the base unit changes (so a legacy serial item on a decimal unit can still be activated or deactivated). (b) Switching a flag ON is refused while the item holds a non-zero cost position in any warehouse (tracking_change_item_has_stock),
-- while it sits on a Draft or Submitted stock document, a Draft or Submitted stocktake, an Approved stock document that is not executed yet (no stock posting) or a generated stock adjustment that is not posted (tracking_change_item_in_use),
-- and while the latest row of its negative-stock eligibility history is set (tracking_change_item_negative_eligible). The trigger is NOT stricter than the service rule (the service also treats an approved stocktake with a non-zero
-- variance as open, which needs the current book quantity and stays a service rule). Switching a flag OFF is refused while the item has an open document of the kinds above (tracking_change_item_in_use); a tracking balance does not
-- exist before slice S2, which must add that check. Serialisation with postings: the UPDATE holds the item row lock, and every stock document, stocktake and adjustment path takes the item rows FOR SHARE before it writes.
-- The runtime role holds SELECT and INSERT on both registers (grants are outside the migration, see CompanyRuntimePrivileges), never UPDATE, DELETE or TRUNCATE.

CREATE TABLE t_e385f7b1 (
    c_7e5bb70c uuid NOT NULL,
    c_08a3bc13 uuid NOT NULL,
    c_37e54410 varchar(50) NOT NULL,
    c_da62e78a date NULL,
    c_c7d54883 date NULL,
    c_0f0a573a uuid NULL,
    c_9593d067 uuid NULL,
    c_4b0cf441 timestamptz NOT NULL,
    CONSTRAINT k_880e3383 PRIMARY KEY (c_7e5bb70c),
    CONSTRAINT k_a14fa701 UNIQUE (c_08a3bc13, c_37e54410),
    CONSTRAINT k_d6d7a5be UNIQUE (c_7e5bb70c, c_08a3bc13),
    CONSTRAINT k_2ae894ad FOREIGN KEY (c_08a3bc13) REFERENCES t_2f2a7184 (c_be51f22e),
    CONSTRAINT k_72f7f644 FOREIGN KEY (c_0f0a573a) REFERENCES t_e92d29e5 (c_9a59d13e),
    CONSTRAINT k_03e396fa FOREIGN KEY (c_9593d067) REFERENCES t_ef411fe9 (c_a56d5ec0),
    CONSTRAINT k_a6af9498 CHECK (c_37e54410 = upper(btrim(c_37e54410)) AND char_length(c_37e54410) >= 1
        AND num_nonnulls(c_0f0a573a, c_9593d067) <= 1
        AND (c_da62e78a IS NULL OR c_c7d54883 IS NULL OR c_da62e78a <= c_c7d54883))
);
CREATE INDEX k_0a225847 ON t_e385f7b1 (c_08a3bc13, c_c7d54883);

CREATE TABLE t_fa8fc346 (
    c_70970188 uuid NOT NULL,
    c_b4b9d6e6 uuid NOT NULL,
    c_d8173537 varchar(100) NOT NULL,
    c_eb3368d2 uuid NULL,
    c_49e7e7a8 date NULL,
    c_70c112bf uuid NULL,
    c_709a1ade uuid NULL,
    c_95fa87bd smallint NOT NULL,
    c_18919009 uuid NULL,
    c_9148496a timestamptz NOT NULL,
    CONSTRAINT k_b8fec7cb PRIMARY KEY (c_70970188),
    CONSTRAINT k_bca3d0a5 UNIQUE (c_b4b9d6e6, c_d8173537),
    CONSTRAINT k_a8a1f2fb FOREIGN KEY (c_b4b9d6e6) REFERENCES t_2f2a7184 (c_be51f22e),
    CONSTRAINT k_55241967 FOREIGN KEY (c_eb3368d2, c_b4b9d6e6) REFERENCES t_e385f7b1 (c_7e5bb70c, c_08a3bc13),
    CONSTRAINT k_f5674ec4 FOREIGN KEY (c_70c112bf) REFERENCES t_e92d29e5 (c_9a59d13e),
    CONSTRAINT k_14299304 FOREIGN KEY (c_709a1ade) REFERENCES t_ef411fe9 (c_a56d5ec0),
    CONSTRAINT k_87881ba0 FOREIGN KEY (c_18919009) REFERENCES t_d2006f04 (c_a9f73cc2),
    CONSTRAINT k_42b1ed78 CHECK (c_d8173537 = upper(btrim(c_d8173537)) AND char_length(c_d8173537) >= 1
        AND num_nonnulls(c_70c112bf, c_709a1ade) <= 1
        AND c_95fa87bd IN (1, 2) AND ((c_95fa87bd = 1) = (c_18919009 IS NOT NULL)))
);
CREATE INDEX k_ff2f19ad ON t_fa8fc346 (c_b4b9d6e6, c_95fa87bd);

CREATE FUNCTION f_bdfc57c6() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    islot boolean;
    isexp boolean;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the lot register is never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'the lot register is append-only'; END IF;
    SELECT i.c_5a28ea5e, i.c_6617f8f5 INTO islot, isexp FROM t_2f2a7184 i WHERE i.c_be51f22e = NEW.c_08a3bc13;
    IF num_nonnulls(NEW.c_0f0a573a, NEW.c_9593d067) <> 1 THEN RAISE EXCEPTION 'a lot is registered by exactly one source'; END IF;
    IF NOT (COALESCE(islot, false) OR COALESCE(isexp, false)) THEN RAISE EXCEPTION 'a lot belongs to an item with the lot or the expiry flag'; END IF;
    IF isexp AND NEW.c_c7d54883 IS NULL THEN RAISE EXCEPTION 'a lot of an item with the expiry flag needs an expiry date'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_73fb258e BEFORE INSERT OR UPDATE OR DELETE ON t_e385f7b1 FOR EACH ROW EXECUTE FUNCTION f_bdfc57c6();
CREATE TRIGGER r_cad4242c BEFORE TRUNCATE ON t_e385f7b1 FOR EACH STATEMENT EXECUTE FUNCTION f_bdfc57c6();

CREATE FUNCTION f_4733caf8() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    isserial boolean;
    isexp boolean;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the serial register is never emptied as a whole'; END IF;
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'serial numbers are never deleted'; END IF;
    IF TG_OP = 'INSERT' THEN
        SELECT i.c_f913e227, i.c_6617f8f5 INTO isserial, isexp FROM t_2f2a7184 i WHERE i.c_be51f22e = NEW.c_b4b9d6e6;
        IF num_nonnulls(NEW.c_70c112bf, NEW.c_709a1ade) <> 1 THEN RAISE EXCEPTION 'a serial number is registered by exactly one source'; END IF;
        IF NOT COALESCE(isserial, false) THEN RAISE EXCEPTION 'a serial number belongs to an item with the serial flag'; END IF;
        IF isexp AND NEW.c_49e7e7a8 IS NULL THEN RAISE EXCEPTION 'a serial of an item with the expiry flag needs an expiry date'; END IF;
        IF NEW.c_95fa87bd <> 1 THEN RAISE EXCEPTION 'a new serial number is in stock'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.c_70970188 <> OLD.c_70970188 OR NEW.c_b4b9d6e6 <> OLD.c_b4b9d6e6 OR NEW.c_d8173537 <> OLD.c_d8173537
       OR NEW.c_eb3368d2 IS DISTINCT FROM OLD.c_eb3368d2 OR NEW.c_49e7e7a8 IS DISTINCT FROM OLD.c_49e7e7a8
       OR NEW.c_70c112bf IS DISTINCT FROM OLD.c_70c112bf OR NEW.c_709a1ade IS DISTINCT FROM OLD.c_709a1ade OR NEW.c_9148496a <> OLD.c_9148496a THEN
        RAISE EXCEPTION 'only the state and the warehouse of a serial number can change';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_c3e7c5dd BEFORE INSERT OR UPDATE OR DELETE ON t_fa8fc346 FOR EACH ROW EXECUTE FUNCTION f_4733caf8();
CREATE TRIGGER r_199ff78c BEFORE TRUNCATE ON t_fa8fc346 FOR EACH STATEMENT EXECUTE FUNCTION f_4733caf8();

CREATE FUNCTION f_25e865e1() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    decimals integer;
    switched_on boolean;
    switched_off boolean;
BEGIN
    IF NEW.c_f913e227 AND (TG_OP = 'INSERT' OR NOT OLD.c_f913e227 OR NEW.c_63bb9134 <> OLD.c_63bb9134) THEN
        SELECT u.c_1ee2fd51 INTO decimals FROM t_aa91e313 u WHERE u.c_1a9eb66f = NEW.c_63bb9134;
        IF COALESCE(decimals, 0) > 0 THEN RAISE EXCEPTION 'serial_item_needs_whole_unit'; END IF;
    END IF;
    IF TG_OP = 'INSERT' THEN RETURN NEW; END IF;
    switched_on := (NEW.c_5a28ea5e AND NOT OLD.c_5a28ea5e) OR (NEW.c_f913e227 AND NOT OLD.c_f913e227) OR (NEW.c_6617f8f5 AND NOT OLD.c_6617f8f5);
    switched_off := (OLD.c_5a28ea5e AND NOT NEW.c_5a28ea5e) OR (OLD.c_f913e227 AND NOT NEW.c_f913e227) OR (OLD.c_6617f8f5 AND NOT NEW.c_6617f8f5);
    IF NOT (switched_on OR switched_off) THEN RETURN NEW; END IF;
    IF switched_on THEN
        IF COALESCE((SELECT f.c_7d66a9cb FROM t_3fb62185 f WHERE f.c_59aa8519 = NEW.c_be51f22e ORDER BY f.c_dd9030ed DESC LIMIT 1), false) THEN
            RAISE EXCEPTION 'tracking_change_item_negative_eligible';
        END IF;
        IF EXISTS (SELECT 1 FROM t_a2903683 p WHERE p.c_3380c61e = NEW.c_be51f22e AND p.c_8e61b559 <> 0) THEN RAISE EXCEPTION 'tracking_change_item_has_stock'; END IF;
    END IF;
    IF EXISTS (SELECT 1 FROM t_53dfc3d8 l JOIN t_e92d29e5 d ON d.c_9a59d13e = l.c_15325713
               WHERE l.c_2ca8e448 = NEW.c_be51f22e AND (d.c_3fc0f063 IN (1, 2)
                     OR (d.c_3fc0f063 = 3 AND NOT EXISTS (SELECT 1 FROM t_4d4b251f p WHERE p.c_eb889fd0 = d.c_9a59d13e))))
       OR EXISTS (SELECT 1 FROM t_d1e0ca90 l JOIN t_994f8458 s ON s.c_2ac20938 = l.c_f16a23dd
                  WHERE l.c_0ee93266 = NEW.c_be51f22e AND s.c_941ef8c3 IN (1, 2))
       OR EXISTS (SELECT 1 FROM t_98f8a941 l JOIN t_ef411fe9 a ON a.c_a56d5ec0 = l.c_132a508f
                  WHERE l.c_b47d52ef = NEW.c_be51f22e AND NOT EXISTS (SELECT 1 FROM t_fb4a8e51 p WHERE p.c_c4df29e1 = a.c_a56d5ec0)) THEN
        RAISE EXCEPTION 'tracking_change_item_in_use';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_7760eba6 BEFORE INSERT OR UPDATE ON t_2f2a7184 FOR EACH ROW EXECUTE FUNCTION f_25e865e1();
REVOKE ALL ON TABLE t_e385f7b1 FROM PUBLIC;
REVOKE ALL ON TABLE t_fa8fc346 FROM PUBLIC;
