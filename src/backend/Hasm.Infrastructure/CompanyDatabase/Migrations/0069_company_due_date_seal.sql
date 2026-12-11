-- Migration 0069: sealed due date of a commercial document (Phase 3.17 prerequisite P-TERMS, docs/PHASE-3.17.md, Q-R11). Forward-only and ADDITIVE: TWO new nullable columns and ONE new check constraint on the
-- EXISTING commercial document table, ONE new trigger function and ONE new trigger on it. No existing function, trigger, constraint, column or row is replaced or modified; no row is read, backfilled or seeded; no default is set.
-- INERT: nothing writes the columns (no invoice type is registered, no approval step seals a due date), so they stay NULL for every existing and every new document until a later authorized slice writes them.
-- WHAT IT IS: the contractual due date of a document and the payment terms in days it was derived from, sealed ONCE at the approval (submitted -> approved) and never changed afterwards. The due date must equal the document
-- date plus the sealed days (invoice date plus the party term days, docs/PHASE-3.17.md section 2 item 7); the days are copied from the party role by the approving service (this migration does not read the party role).
-- Both columns are NULL together or set together; a document of a type that has no terms keeps both NULL. Only an approved (or later cancelled) document carries a seal; a document returned to draft has it dropped by the trigger.
-- The seal rule is a SEPARATE trigger (the existing document guard function is NOT replaced, so no function-replacement approval is involved).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0069-due-date-seal.cjs (logical dictionary: CompanySchema.DueDateSeal.cs). Do not edit by hand: re-run the generator.

ALTER TABLE t_04d17dc0 ADD COLUMN c_cf09e9a3 date NULL;
ALTER TABLE t_04d17dc0 ADD COLUMN c_4a9d5d4e integer NULL;
ALTER TABLE t_04d17dc0 ADD CONSTRAINT k_edda0d9c CHECK ((c_cf09e9a3 IS NULL) = (c_4a9d5d4e IS NULL)
    AND (c_4a9d5d4e IS NULL OR (c_4a9d5d4e >= 0 AND c_cf09e9a3 = c_e55881ff + c_4a9d5d4e)));

CREATE FUNCTION f_45c5be80() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_cf09e9a3 IS NOT NULL THEN RAISE EXCEPTION 'a new commercial document carries no sealed due date'; END IF;
        RETURN NEW;
    END IF;
    -- a document returned to draft (withdrawal, reopening, re-approval after a material edit) loses its approval, seal and snapshots (CommercialDocumentService.ToDraftAsync): its due date is dropped with them and re-derived at the next approval
    IF NEW.c_8cb62046 = 1 THEN
        NEW.c_cf09e9a3 := NULL;
        NEW.c_4a9d5d4e := NULL;
        RETURN NEW;
    END IF;
    IF OLD.c_cf09e9a3 IS NOT NULL THEN
        IF NEW.c_cf09e9a3 IS DISTINCT FROM OLD.c_cf09e9a3 OR NEW.c_4a9d5d4e IS DISTINCT FROM OLD.c_4a9d5d4e THEN
            RAISE EXCEPTION 'the sealed due date of a commercial document never changes'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.c_cf09e9a3 IS NOT NULL AND NOT (OLD.c_8cb62046 = 2 AND NEW.c_8cb62046 = 3) THEN
        RAISE EXCEPTION 'the due date is sealed only by the approval of a submitted document';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_be31f3f8 BEFORE INSERT OR UPDATE ON t_04d17dc0 FOR EACH ROW EXECUTE FUNCTION f_45c5be80();
