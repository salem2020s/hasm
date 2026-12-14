-- Migration 0073: recurring run ledger (Phase 3.21 slice a). Forward-only and ADDITIVE: ONE new table, its guard function and triggers; no existing object is replaced or modified; nothing is seeded; runtime privileges are NOT granted
-- here (CompanyRuntimePrivileges: SELECT, INSERT, UPDATE; never DELETE or TRUNCATE).
-- INERT: nothing registers a recurring template, nothing schedules or claims a cycle in production, and nothing creates a document from a cycle (no posting, no approval, auto approval stays an open owner question, AR-34): the table stays empty.
-- WHAT IT IS: one row per (template, cycle). The unique (template, cycle index) pair IS the idempotency key (Recurring/RecurrenceSchedule.IdempotencyKey): a second claim of the same cycle, from any number of concurrent
-- schedulers, finds the existing row and creates nothing. A run is Claimed (1), then Produced (2: the document it created, FINAL, and one cycle document can belong to one run only) or Failed (3: kept with its reason;
-- a retry moves it back to Claimed and counts the attempt; the history of a cycle is never deleted). template_id is an opaque uuid: the template model itself is a later slice (no FK until it exists).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0073-recurring-run-ledger.cjs (logical dictionary: CompanySchema.RecurringRun.cs). Do not edit by hand: re-run the generator.

CREATE TABLE t_b0b1603a (
    c_cbf6bfab uuid NOT NULL,
    c_24bb196e uuid NOT NULL,
    c_6e9a181b integer NOT NULL,
    c_fb9688a3 date NOT NULL,
    c_534a3649 smallint NOT NULL,
    c_ce7a93ac text NULL,
    c_8a1395c2 uuid NULL,
    c_6c4b2c94 text NULL,
    c_c96ac947 integer NOT NULL,
    c_fed537eb uuid NOT NULL,
    c_0c460cf8 timestamptz NOT NULL,
    c_e5776c29 timestamptz NULL,
    c_84248def bigint NOT NULL,
    CONSTRAINT k_c4e35219 PRIMARY KEY (c_cbf6bfab),
    CONSTRAINT k_ab040465 UNIQUE (c_24bb196e, c_6e9a181b),
    CONSTRAINT k_2058d5f0 CHECK (c_6e9a181b >= 0 AND c_c96ac947 >= 1 AND c_84248def >= 1 AND c_534a3649 IN (1, 2, 3)
        AND (c_ce7a93ac IS NULL OR (c_ce7a93ac = btrim(c_ce7a93ac) AND char_length(c_ce7a93ac) BETWEEN 1 AND 64))
        AND (c_6c4b2c94 IS NULL OR (c_6c4b2c94 = btrim(c_6c4b2c94) AND char_length(c_6c4b2c94) BETWEEN 1 AND 200))),
    CONSTRAINT k_8917c1bb CHECK (
        (c_534a3649 = 1 AND c_ce7a93ac IS NULL AND c_8a1395c2 IS NULL AND c_6c4b2c94 IS NULL AND c_e5776c29 IS NULL)
        OR (c_534a3649 = 2 AND c_ce7a93ac IS NOT NULL AND c_8a1395c2 IS NOT NULL AND c_6c4b2c94 IS NULL AND c_e5776c29 IS NOT NULL)
        OR (c_534a3649 = 3 AND c_ce7a93ac IS NULL AND c_8a1395c2 IS NULL AND c_6c4b2c94 IS NOT NULL AND c_e5776c29 IS NOT NULL))
);
-- one cycle document belongs to ONE run: a document id can never be produced twice
CREATE UNIQUE INDEX k_85b5241e ON t_b0b1603a (c_ce7a93ac, c_8a1395c2) WHERE c_8a1395c2 IS NOT NULL;

CREATE FUNCTION f_4c6f886a() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.c_534a3649 <> 1 OR NEW.c_c96ac947 <> 1 OR NEW.c_84248def <> 1 THEN
            RAISE EXCEPTION 'a recurring run is claimed first (status 1, attempt 1, revision 1)'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.c_cbf6bfab IS DISTINCT FROM OLD.c_cbf6bfab OR NEW.c_24bb196e IS DISTINCT FROM OLD.c_24bb196e
       OR NEW.c_6e9a181b IS DISTINCT FROM OLD.c_6e9a181b OR NEW.c_fb9688a3 IS DISTINCT FROM OLD.c_fb9688a3 THEN
        RAISE EXCEPTION 'the identity of a recurring run (template, cycle) never changes'; END IF;
    IF OLD.c_534a3649 = 2 THEN RAISE EXCEPTION 'a produced recurring run is final'; END IF;
    IF NEW.c_84248def <> OLD.c_84248def + 1 THEN RAISE EXCEPTION 'the revision of a recurring run advances by one'; END IF;
    IF OLD.c_534a3649 = 1 AND NEW.c_534a3649 IN (2, 3) THEN
        IF NEW.c_c96ac947 <> OLD.c_c96ac947 OR NEW.c_fed537eb <> OLD.c_fed537eb OR NEW.c_0c460cf8 <> OLD.c_0c460cf8 THEN
            RAISE EXCEPTION 'completing a recurring run does not change its claim'; END IF;
        RETURN NEW;
    END IF;
    IF OLD.c_534a3649 = 3 AND NEW.c_534a3649 = 1 THEN
        IF NEW.c_c96ac947 <> OLD.c_c96ac947 + 1 THEN RAISE EXCEPTION 'a retry counts one more attempt'; END IF;
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'this recurring run status change is not allowed';
END;
$$;
CREATE FUNCTION f_72f91726() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'recurring run rows are never deleted';
END;
$$;
CREATE TRIGGER r_b5e8a784 BEFORE INSERT OR UPDATE ON t_b0b1603a FOR EACH ROW EXECUTE FUNCTION f_4c6f886a();
CREATE TRIGGER r_f4714f48 BEFORE DELETE ON t_b0b1603a FOR EACH ROW EXECUTE FUNCTION f_72f91726();
CREATE TRIGGER r_3981d10f BEFORE TRUNCATE ON t_b0b1603a FOR EACH STATEMENT EXECUTE FUNCTION f_72f91726();
