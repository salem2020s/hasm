-- Migration 0060: the per-company tracking settings singleton holding the "expiring soon" window (Phase 3.8C slice S3a, plan docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md S3a and OQ-6, decision D-486).
-- Forward-only and ADDITIVE: ONE new table with its structural guard (one new function, two new triggers on the NEW table) and ONE seeded row (the default of 30 days, OQ-6). No existing function, trigger, constraint, table or row is replaced, dropped or modified.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0060-tracking-settings.cjs (logical dictionary: CompanySchema.TrackingSettings.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: the number of days before the effective expiry date within which a lot or serial is shown as "expiring soon". It is DISPLAY ONLY: it never affects a posting or a refusal (only expired stock is refused, D-481); the derived expiry state is never stored.
-- Zero switches the "expiring soon" state off. The row is a permanent singleton (id 1, seeded); the guard refuses INSERT, DELETE and TRUNCATE and lets an UPDATE through only as a counted (+1) and dated revision with the id unchanged.
-- The runtime role holds SELECT and UPDATE (the change is audited by the service in the same transaction), never INSERT, DELETE or TRUNCATE (see CompanyRuntimePrivileges).

CREATE TABLE t_7aebcbd4 (
    c_90a2d901 smallint NOT NULL,
    c_710a6422 integer NOT NULL,
    c_d4316954 bigint NOT NULL DEFAULT 0,
    c_29bd8fef uuid NULL,
    c_3fd2dd94 timestamptz NULL,
    CONSTRAINT k_3680b642 PRIMARY KEY (c_90a2d901),
    CONSTRAINT k_bd860349 CHECK (c_90a2d901 = 1),
    CONSTRAINT k_b06dd718 CHECK (c_710a6422 BETWEEN 0 AND 365)
);
INSERT INTO t_7aebcbd4 (c_90a2d901, c_710a6422) VALUES (1, 30);

CREATE FUNCTION f_9668de66() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the tracking settings are never emptied'; END IF;
    IF TG_OP <> 'UPDATE' THEN RAISE EXCEPTION 'the tracking settings row is permanent'; END IF;
    IF NEW.c_90a2d901 <> OLD.c_90a2d901 THEN RAISE EXCEPTION 'the tracking settings row is permanent'; END IF;
    IF NEW.c_d4316954 <> OLD.c_d4316954 + 1 OR NEW.c_3fd2dd94 IS NULL OR NEW.c_29bd8fef IS NULL THEN RAISE EXCEPTION 'the tracking settings change only as a counted, dated and attributed revision'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_0d148612 BEFORE INSERT OR UPDATE OR DELETE ON t_7aebcbd4 FOR EACH ROW EXECUTE FUNCTION f_9668de66();
CREATE TRIGGER r_7ec95b09 BEFORE TRUNCATE ON t_7aebcbd4 FOR EACH STATEMENT EXECUTE FUNCTION f_9668de66();
