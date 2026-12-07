-- Migration 0057: the reconciliation of the tracking ledger with the cost position from BOTH sides, and the "no tracking balance" rule of switching a tracking flag OFF (Phase 3.8C slice S2b, design docs/PHASE-3.8C-DESIGN.md sections 5.1, 5.2 and 11 (T1, T9, T10), plan docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md S2b, owner decisions D-219 and D-256, record D-470).
-- Forward-only and ADDITIVE: NEW functions and NEW triggers only; no table is created, no column added, no row written, no grant changed. Three of the triggers sit on tables that already exist and are named here on purpose (plan section 3 rule 1): a deferred constraint trigger on the COST ENTRY table of
-- migration 0014 (the hot table: it runs after every cost entry), and a row trigger on the ITEM table (BEFORE UPDATE, only when a tracking flag goes from on to off). The triggers of the tracking tables of migration 0056 are new triggers on tables of the same phase.
-- No existing function, trigger, constraint, index, table or row is replaced, dropped, disabled, read for change or modified (the triggers of migrations 0020, 0054 and 0056 on the item, tracking and serial tables stay and keep their own refusals). NOTHING WRITES the tracking tables yet: the posting of tracked
-- items stays refused by the services (tracked_item_not_supported_yet) until slice S2c, so production behaviour is unchanged and every new trigger finds nothing to compare. Opaque physical names (D-029) generated deterministically by tools/schema/company-0057-tracking-reconciliation.cjs
-- (logical dictionary: CompanySchema.TrackingReconciliation.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (1), T1 from the TRACKING side: at commit, for every item and warehouse that a tracking entry or a tracking balance touched in the transaction, the TRACKED QUANTITY (the sum of the lot balances plus the number of serial numbers in stock in that warehouse) must equal the
-- quantity of the cost position of the item and warehouse (no position row counts as zero). One shared comparison function is called by the three triggers. It takes the position row lock (FOR NO KEY UPDATE, the lock the costing engine's own update takes) BEFORE it reads the lot and serial figures, so two
-- concurrent transactions cannot both pass on a stale figure: the second waits for the first and then reads what it committed (under REPEATABLE READ the lock raises a serialization failure instead of passing on the old snapshot).
-- An item that carries BOTH a lot and a serial flag is counted as the sum of both ledgers (a serial entry names no lot): a writer that records the same unit as a lot entry AND as a serial entry double counts and aborts at commit (fail closed; recorded as a requirement of slice S2c in D-470).
--
-- WHAT THIS IS (2), T1 from the COST side: a deferred constraint trigger on every cost entry makes the same comparison, but only for an item that is tracked AT THAT MOMENT (the lot, serial or expiry flag on the item row). The first statement of the trigger is the primary-key lookup of the item row; an item that is not
-- tracked leaves at once, before any position, balance or serial figure is read, so the cost of an ordinary stock posting is one index lookup per cost entry at commit. A cost entry written for a tracked item with no tracking rows at all (another caller, a future path that forgets the tracking, raw SQL) therefore aborts at commit.
-- A tracked item that already holds stock with no tracking (a legacy item, frozen today, plan CQ-15) cannot be posted: the engine refuses it, and the commit check would too.
--
-- WHAT THIS IS (3), T10: switching a tracking flag (lot, serial or expiry) OFF is refused (tracking_change_item_has_tracking_balance) while the item has a tracking balance: a lot balance other than zero or a serial number in stock. The check is a NEW function and trigger (the S1b trigger of migration 0054
-- is untouched): it fires only when a flag goes from on to off, it runs while the item row is locked by the UPDATE (every stock path takes the item row FOR SHARE before it writes, so a flag change and a posting serialise), and it also locks the cost positions of the item (FOR NO KEY UPDATE) so that a posting
-- committed after the snapshot of a REPEATABLE READ transaction is seen as a serialization failure rather than missed. Switching a flag OFF for an item whose tracking history is fully consumed (all balances zero, no serial in stock) stays allowed; its history stays.

CREATE FUNCTION f_f5a68aa5(p_item uuid, p_warehouse uuid) RETURNS void LANGUAGE plpgsql AS $$
DECLARE
    pos numeric;
    lots numeric;
    serials bigint;
BEGIN
    SELECT p.c_8e61b559 INTO pos FROM t_a2903683 p WHERE p.c_3380c61e = p_item AND p.c_f0a91938 = p_warehouse FOR NO KEY UPDATE;
    SELECT COALESCE(SUM(b.c_656dcd93), 0) INTO lots FROM t_5c3b7820 b WHERE b.c_e8ae0d0a = p_item AND b.c_23ca1b14 = p_warehouse;
    SELECT count(*) INTO serials FROM t_fa8fc346 s WHERE s.c_b4b9d6e6 = p_item AND s.c_95fa87bd = 1 AND s.c_18919009 = p_warehouse;
    IF lots + serials <> COALESCE(pos, 0) THEN RAISE EXCEPTION 'the tracked quantity of an item in a warehouse equals its cost position'; END IF;
END;
$$;

CREATE FUNCTION f_ac285a59() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM f_f5a68aa5(NEW.c_511f5f2e, NEW.c_7d803671);
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_fec95eb4 AFTER INSERT ON t_4c535941 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_ac285a59();

CREATE FUNCTION f_e1e3dd2e() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM f_f5a68aa5(NEW.c_e8ae0d0a, NEW.c_23ca1b14);
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_4962cd04 AFTER INSERT OR UPDATE ON t_5c3b7820 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_e1e3dd2e();

CREATE FUNCTION f_5ce8df0f() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    tracked boolean;
BEGIN
    SELECT (i.c_5a28ea5e OR i.c_f913e227 OR i.c_6617f8f5) INTO tracked FROM t_2f2a7184 i WHERE i.c_be51f22e = NEW.c_9ee52677;
    IF COALESCE(tracked, false) THEN PERFORM f_f5a68aa5(NEW.c_9ee52677, NEW.c_0f65c03c); END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_04034e1c AFTER INSERT ON t_bc727c1d DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_5ce8df0f();

CREATE FUNCTION f_f7028fde() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM p.c_6b4abdd9 FROM t_a2903683 p WHERE p.c_3380c61e = NEW.c_be51f22e FOR NO KEY UPDATE;
    IF EXISTS (SELECT 1 FROM t_5c3b7820 b WHERE b.c_e8ae0d0a = NEW.c_be51f22e AND b.c_656dcd93 <> 0)
       OR EXISTS (SELECT 1 FROM t_fa8fc346 s WHERE s.c_b4b9d6e6 = NEW.c_be51f22e AND s.c_95fa87bd = 1) THEN
        RAISE EXCEPTION 'tracking_change_item_has_tracking_balance';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_db525879 BEFORE UPDATE ON t_2f2a7184 FOR EACH ROW
    WHEN ((OLD.c_5a28ea5e AND NOT NEW.c_5a28ea5e) OR (OLD.c_f913e227 AND NOT NEW.c_f913e227) OR (OLD.c_6617f8f5 AND NOT NEW.c_6617f8f5)) EXECUTE FUNCTION f_f7028fde();
