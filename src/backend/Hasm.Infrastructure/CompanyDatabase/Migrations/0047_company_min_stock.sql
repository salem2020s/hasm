-- Migration 0047: minimum stock level per item and warehouse (owner decision D-296 P3, backend slice). Forward-only and ADDITIVE: ONE new table with ONE guard; no existing object is dropped or replaced, no
-- existing row is read or modified, nothing is seeded. Opaque physical names (D-029) generated deterministically by tools/schema/company-0047-min-stock.cjs (logical dictionary: CompanySchema.MinStock.cs).
-- Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: the configurable minimum stock threshold of a stockable item in one warehouse, in the item's BASE unit. An UNSET threshold is the ABSENCE of a row, and an absent row disables the alert
-- (clearing a threshold deletes the row; the change is audited by the service). The table is configuration only: it is never read by posting, costing, valuation or the ledger, it holds no balance and no
-- reservation, and it creates no stock movement, journal entry or purchase document (owner decision: no automatic purchase order). Invariants enforced by PostgreSQL:
--   * one row per item and warehouse (the primary key); the quantity is positive and below 1000000000 (the range of every stock quantity), numeric(28,10) like every quantity of the costing ledger;
--   * only a GOODS item (item type 1) can have a threshold; the item and the warehouse never change on a row, and neither do the creation stamp and creator;
--   * the revision starts at 1 and rises by exactly one per change (optimistic concurrency); a row may be deleted (clear) but the table is never truncated.
-- The runtime role holds SELECT, INSERT, UPDATE and DELETE (grants are outside the migration, see CompanyRuntimePrivileges), never TRUNCATE.

CREATE TABLE t_09a3bab5 (
    c_339fa219 uuid NOT NULL,
    c_c16a5a2e uuid NOT NULL,
    c_68a96f6f numeric(28,10) NOT NULL,
    c_91c39291 bigint NOT NULL,
    c_aa74f79a uuid NOT NULL,
    c_2ff5d7ea timestamptz NOT NULL,
    c_4248b236 uuid NOT NULL,
    c_8c5dac97 timestamptz NOT NULL,
    CONSTRAINT k_0aa2eae8 PRIMARY KEY (c_339fa219, c_c16a5a2e),
    CONSTRAINT k_bc07c8b3 FOREIGN KEY (c_339fa219) REFERENCES t_2f2a7184 (c_be51f22e),
    CONSTRAINT k_422d49bb FOREIGN KEY (c_c16a5a2e) REFERENCES t_d2006f04 (c_a9f73cc2),
    CONSTRAINT k_7a55f4a7 CHECK (c_91c39291 >= 1 AND c_68a96f6f > 0 AND c_68a96f6f < 1000000000)
);
CREATE INDEX k_4a4b4e3f ON t_09a3bab5 (c_c16a5a2e);

CREATE FUNCTION f_1b073fc5() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    itype smallint;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'minimum stock levels are never emptied as a whole'; END IF;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
    IF TG_OP = 'INSERT' THEN
        SELECT i.c_74e6031c INTO itype FROM t_2f2a7184 i WHERE i.c_be51f22e = NEW.c_339fa219;
        IF itype IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'a minimum stock level is set for a goods item only'; END IF;
        IF NEW.c_91c39291 <> 1 THEN RAISE EXCEPTION 'a new minimum stock level starts at revision 1'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.c_339fa219 <> OLD.c_339fa219 OR NEW.c_c16a5a2e <> OLD.c_c16a5a2e
       OR NEW.c_aa74f79a <> OLD.c_aa74f79a OR NEW.c_2ff5d7ea <> OLD.c_2ff5d7ea THEN
        RAISE EXCEPTION 'the item, warehouse and creation stamp of a minimum stock level never change';
    END IF;
    IF NEW.c_91c39291 <> OLD.c_91c39291 + 1 THEN RAISE EXCEPTION 'the revision of a minimum stock level rises by exactly one'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_364a911d BEFORE INSERT OR UPDATE OR DELETE ON t_09a3bab5 FOR EACH ROW EXECUTE FUNCTION f_1b073fc5();
CREATE TRIGGER r_3c2ef3f7 BEFORE TRUNCATE ON t_09a3bab5 FOR EACH STATEMENT EXECUTE FUNCTION f_1b073fc5();
REVOKE ALL ON TABLE t_09a3bab5 FROM PUBLIC;
