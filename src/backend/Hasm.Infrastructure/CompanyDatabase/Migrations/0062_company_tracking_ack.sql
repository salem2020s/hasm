-- Migration 0062: the explicit, audited company acknowledgement that serial tracking is QUANTITY-ONLY (Phase 3.8C, owner decision OQ-3 option (b) of 2026-12-08, D-485 (2), decision D-488).
-- Forward-only and ADDITIVE: ONE new table with its structural guard (one new function, two new triggers). No existing function, trigger, constraint, table or row is replaced, dropped, read for change or modified; nothing is seeded
-- or backfilled: a company has NO acknowledgement until its operator records one.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0062-tracking-ack.cjs (logical dictionary: CompanySchema.TrackingAck.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: the record that the company knows that lot and serial tracking is a QUANTITY and IDENTITY register only and gives NO specific-identification costing (D-256 CQ-10/11): the cost of a serial item is still the cost
-- method of its item group, never the cost of the individual serial. Goods that need individual serial-specific costing stay unsupported (activation of tracked-item posting is refused until this acknowledgement exists). The row has
-- NO cost effect and no amount.
--
-- WHAT THE GUARD REFUSES, FOR EVERY WRITER (raw SQL and the owner connection included): any UPDATE, DELETE and TRUNCATE (append-only: the acknowledgement can be recorded once and never changed or withdrawn). The table allows ONE row
-- (the kind is the primary key and the only value allowed is 1), so a second acknowledgement is refused by PostgreSQL (the service reads first and treats it as idempotent). The time of the acknowledgement is assigned by the guard
-- itself (clock_timestamp()) and overwrites any value the writer supplied. The person (the responsible person named by the operator) and the reason are mandatory and trimmed. The audit event is written by the service in the
-- same transaction. The runtime role holds NO privilege on this table (it is read and written only by the offline Hasm.Admin command on the owner connection; see CompanyRuntimePrivileges: a table that is not listed is not accessible).

CREATE TABLE t_19b06d8b (
    c_b5d02598 smallint NOT NULL,
    c_0a503c3a varchar(200) NOT NULL,
    c_6bb95a0f varchar(500) NOT NULL,
    c_e3e4d27d timestamptz NOT NULL,
    CONSTRAINT k_025abccd PRIMARY KEY (c_b5d02598),
    CONSTRAINT k_f3b2a058 CHECK (c_b5d02598 = 1
        AND c_0a503c3a = btrim(c_0a503c3a) AND char_length(c_0a503c3a) >= 1
        AND c_6bb95a0f = btrim(c_6bb95a0f) AND char_length(c_6bb95a0f) >= 1)
);

CREATE FUNCTION f_bf8cfd5a() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the tracking acknowledgement is never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'the tracking acknowledgement is append-only'; END IF;
    NEW.c_e3e4d27d := clock_timestamp();
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_d4838876 BEFORE INSERT OR UPDATE OR DELETE ON t_19b06d8b FOR EACH ROW EXECUTE FUNCTION f_bf8cfd5a();
CREATE TRIGGER r_0c0cafca BEFORE TRUNCATE ON t_19b06d8b FOR EACH STATEMENT EXECUTE FUNCTION f_bf8cfd5a();
