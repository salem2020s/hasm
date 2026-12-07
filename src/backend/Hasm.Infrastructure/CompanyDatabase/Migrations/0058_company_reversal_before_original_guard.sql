-- Migration 0058: a reversal is never dated before its original (PKG-FIN-01 rule R3, owner decision OD-FIN-A option A recorded 2026-12-07, D-472, decision D-476).
-- Forward-only and ADDITIVE: ONE new function and ONE new trigger on the journal entry table. No existing function, trigger, constraint, table or row is replaced, read or modified (the year-end functions of
-- migration 0009 and the trigger of migration 0055 stay byte-identical, D-190 safeguard 1); nothing is seeded and no existing row is touched or repaired.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0058-reversal-before-original-guard.cjs (logical dictionary: CompanySchema.ReversalBeforeOriginalGuard.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS, FOR EVERY WRITER: a reversal entry (type 2) is never dated earlier than the entry it reverses (same day and later are allowed). Closed periods stay governed by the posting-grade period gate
-- of migration 0009 (a reversal is posted into a Soft or Final Closed period only as that gate allows); this trigger adds no period rule of its own.
--
-- WHEN IT FIRES (same shape as the migration 0055 trigger): a row of type 2 that references an original, on INSERT, and on UPDATE of a row whose status is not yet Posted, Reversed or Cancelled (so a date edited on
-- a draft, and the submit, approve and post transitions, are judged). Rows that are Posted (4), Reversed (5) or Cancelled (6) before the update are never re-evaluated: posted history is never judged or repaired,
-- and an early-dated legacy draft can still be cancelled (the new status 6 is not judged) but cannot be posted. The refusal is the stable code reversal_before_original (the exception message).

CREATE FUNCTION f_68b22dd3() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    original_date date;
BEGIN
    IF NEW.c_960dbf25 <> 2 OR NEW.c_e11acf50 IS NULL OR NEW.c_4e4c6448 NOT IN (1, 2, 3, 4) THEN RETURN NEW; END IF;
    IF TG_OP = 'UPDATE' AND OLD.c_4e4c6448 IN (4, 5, 6) THEN RETURN NEW; END IF;
    SELECT e.c_4cb99522 INTO original_date FROM t_f3158869 e WHERE e.c_14f317c6 = NEW.c_e11acf50;
    IF FOUND AND NEW.c_4cb99522 < original_date THEN RAISE EXCEPTION 'reversal_before_original'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_816db950 BEFORE INSERT OR UPDATE ON t_f3158869 FOR EACH ROW EXECUTE FUNCTION f_68b22dd3();
