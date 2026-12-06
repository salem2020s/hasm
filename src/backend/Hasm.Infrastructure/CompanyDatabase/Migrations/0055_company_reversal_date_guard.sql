-- Migration 0055: the date of the reversal of a year-end entry (PKG-FIN-01, findings F-330 and F-331, decision D-455).
-- Forward-only and ADDITIVE: ONE new function and ONE new trigger on the journal entry table. No existing function, trigger, constraint, table or row is replaced, read or modified (the year-end functions of
-- migration 0009 stay byte-identical, D-190 safeguard 1); nothing is seeded and no existing row is touched.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0055-reversal-date-guard.cjs (logical dictionary: CompanySchema.ReversalDateGuard.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS, FOR EVERY WRITER: the reversal of a year-end CLOSING entry is dated the date of the closing entry (R1: the last day of the fiscal year, which migration 0009 pins for the closing entry itself) and
-- the reversal of a year-end OPENING-balance entry is dated the date of the opening entry (R2: the first day of the next fiscal year). Any other date corrupts the closed year: a closing reversal dated after the
-- year end leaves the closing counted in the balance sheet of the year end while its reversal falls outside, and the next year inherits an unclosable profit-and-loss balance (F-330).
-- The rule "an ordinary reversal is not dated before its original" (R3) needs an owner decision (OD-FIN-A, OPEN) and is NOT part of this migration.
--
-- WHEN IT FIRES: a row of type 2 (reversal) that references an original, on INSERT, and on UPDATE of a row whose status is not yet Posted, Reversed or Cancelled (so a date edited on a draft, and the submit,
-- approve and post transitions, are judged). It is skipped for rows that are Posted (4), Reversed (5) or Cancelled (6) before the update: posted history is never re-evaluated, a wrong-dated draft that
-- already exists can still be cancelled (the new status 6 is not judged), and the status update of the ORIGINAL entry to Reversed is a different row. The refusals are stable codes (the exception messages):
-- closing_reversal_must_be_dated_year_end and opening_reversal_must_be_dated_opening_date.

CREATE FUNCTION f_5a0b0be5() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    original_date date;
BEGIN
    IF NEW.c_960dbf25 <> 2 OR NEW.c_e11acf50 IS NULL OR NEW.c_4e4c6448 NOT IN (1, 2, 3, 4) THEN RETURN NEW; END IF;
    IF TG_OP = 'UPDATE' AND OLD.c_4e4c6448 IN (4, 5, 6) THEN RETURN NEW; END IF;
    SELECT e.c_4cb99522 INTO original_date FROM t_f3158869 e
     WHERE e.c_14f317c6 = NEW.c_e11acf50
       AND EXISTS (SELECT 1 FROM t_e040bbbc c WHERE c.c_bb26888c = e.c_14f317c6);
    IF FOUND THEN
        IF NEW.c_4cb99522 IS DISTINCT FROM original_date THEN RAISE EXCEPTION 'closing_reversal_must_be_dated_year_end'; END IF;
        RETURN NEW;
    END IF;
    SELECT e.c_4cb99522 INTO original_date FROM t_f3158869 e
     WHERE e.c_14f317c6 = NEW.c_e11acf50
       AND EXISTS (SELECT 1 FROM t_c1779e24 k WHERE k.c_8fcce06f = e.c_14f317c6);
    IF FOUND AND NEW.c_4cb99522 IS DISTINCT FROM original_date THEN RAISE EXCEPTION 'opening_reversal_must_be_dated_opening_date'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_29f061b2 BEFORE INSERT OR UPDATE ON t_f3158869 FOR EACH ROW EXECUTE FUNCTION f_5a0b0be5();
