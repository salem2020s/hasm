-- Migration 0044: physical events of commercial documents (Phase 3.13 slice S3b). Forward-only and ADDITIVE: TWO new append-only tables, ONE new guard on the commercial document table; no existing object is
-- dropped or replaced (the 0028, 0029, 0030 and 0039 functions are untouched), no existing row is read or modified, nothing is seeded. Opaque physical names (D-029) generated deterministically by
-- tools/schema/company-0044-physical-event.cjs (logical dictionary: CompanySchema.PhysicalEvent.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (docs/PHASE-3.13.md "S3 breakdown", slice 3.13-S3b): the SCHEMA ONLY of the physical track. A physical event records that an APPROVED commercial document moved stock once (outbound, inbound, return-in or
-- return-out); its lines carry the quantity per document line. It stores the ids of the stock document and of the costing operation that carry the effect and NO cost, price or amount. NOTHING in the application writes
-- these tables yet (the slices that wire the effect to approval come later); the guards below make a direct statement refused exactly as the service will be.
-- Invariants enforced by PostgreSQL:
--   * a row is never changed or removed (no UPDATE, DELETE or TRUNCATE) in either table; the runtime role holds SELECT and INSERT only (grants are outside the migration, see CompanyRuntimePrivileges);
--   * the event key 'commdoc:<document id>:physical:<ordinal>' is unique per company and equals its document and ordinal (a CHECK), one ordinal per document, the kind is outbound 1, inbound 2, return-in 3 or return-out 4;
--   * an event is recorded only for an APPROVED document (the document row is share-locked FIRST, so a concurrent cancellation or re-approval waits and sees the event) and carries the mode OF its document: a document of
--     the direct mode (1) has exactly one event (ordinal 1), a document of the separate mode (2) may have several (TEAM reading, D-048: plan section 6.2, direct mode = ONE event with key ...:physical:1);
--   * the stock document and the costing operation are each used by at most one event (unique); an outbound or inbound event names its stock document; a costing operation is named only together with a stock document
--     (the return kinds may exist without either, because the quantity side of returns is recorded before their valuation, S3f1/S3f2);
--   * an event names the number of its lines (LineCount) and has exactly that many at commit (a DEFERRED constraint trigger), a line names a line of the event's own document and a position within LineCount, so the set
--     of lines of an event can never grow afterwards; one quantity per document line per event; quantities are positive;
--   * an approved document that has an event can NOT leave the approved status (no cancellation, no sending back to draft, D-051) and cannot change a material field (party, currency, date, mode); its lines are already
--     immutable outside draft (0028). The check of the status change reads the event table and is race-free only at READ COMMITTED, so it refuses any other level (as 0039); the application writes at READ COMMITTED only.

CREATE TABLE t_bc40bf96 (
    c_534cee87 uuid NOT NULL,
    c_031d67ef uuid NOT NULL,
    c_13baaa1f integer NOT NULL,
    c_430d5c31 smallint NOT NULL,
    c_8f44c61c smallint NOT NULL,
    c_b668de8a varchar(100) NOT NULL,
    c_88eac513 uuid NULL,
    c_95f359f7 uuid NULL,
    c_c3a47d14 integer NOT NULL,
    c_94111a05 uuid NOT NULL,
    c_ff19b221 timestamptz NOT NULL,
    CONSTRAINT k_ab981b75 PRIMARY KEY (c_534cee87),
    CONSTRAINT k_a25040f5 FOREIGN KEY (c_031d67ef) REFERENCES t_04d17dc0 (c_cceb8d4c),
    CONSTRAINT k_c5e6597c FOREIGN KEY (c_88eac513) REFERENCES t_e92d29e5 (c_9a59d13e),
    CONSTRAINT k_54272394 FOREIGN KEY (c_95f359f7) REFERENCES t_a648ca40 (c_f47f15da),
    CONSTRAINT k_68b338e2 CHECK (c_13baaa1f BETWEEN 1 AND 1000000 AND c_430d5c31 IN (1, 2, 3, 4) AND c_8f44c61c IN (1, 2)
        AND c_c3a47d14 BETWEEN 1 AND 10000
        AND c_b668de8a = 'commdoc:' || c_031d67ef::text || ':physical:' || c_13baaa1f::text
        AND (c_8f44c61c = 2 OR c_13baaa1f = 1)
        AND (c_430d5c31 NOT IN (1, 2) OR c_88eac513 IS NOT NULL)
        AND (c_95f359f7 IS NULL OR c_88eac513 IS NOT NULL))
);
CREATE UNIQUE INDEX k_7b0cd90f ON t_bc40bf96 (c_b668de8a);
CREATE UNIQUE INDEX k_cd85ac84 ON t_bc40bf96 (c_031d67ef, c_13baaa1f);
CREATE UNIQUE INDEX k_1e009d86 ON t_bc40bf96 (c_88eac513);
CREATE UNIQUE INDEX k_5b4cbe14 ON t_bc40bf96 (c_95f359f7);

CREATE TABLE t_061f78a4 (
    c_08c41cf1 uuid NOT NULL,
    c_98e17048 integer NOT NULL,
    c_ba8e4cdf uuid NOT NULL,
    c_4edc86fb numeric(28,10) NOT NULL,
    CONSTRAINT k_fc1a11e3 PRIMARY KEY (c_08c41cf1, c_98e17048),
    CONSTRAINT k_cea3d1eb FOREIGN KEY (c_08c41cf1) REFERENCES t_bc40bf96 (c_534cee87),
    CONSTRAINT k_9a1fbbb2 FOREIGN KEY (c_ba8e4cdf) REFERENCES t_33fca2e4 (c_57d9a479),
    CONSTRAINT k_90179340 CHECK (c_98e17048 BETWEEN 1 AND 10000 AND c_4edc86fb > 0 AND c_4edc86fb < 1000000000)
);
CREATE UNIQUE INDEX k_8146097f ON t_061f78a4 (c_08c41cf1, c_ba8e4cdf);
CREATE INDEX k_ac764164 ON t_061f78a4 (c_ba8e4cdf);

-- the event row: append-only, and recorded only for an APPROVED document of the same mode. The document is share-locked first (the order of a link, a short close and a document edit: the document row first), so a
-- concurrent cancellation or re-approval of it waits for this transaction and its guard then sees this event.
CREATE FUNCTION f_02bf702f() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    dstatus smallint; dmode smallint;
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'physical event records are append-only'; END IF;
    PERFORM 1 FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_031d67ef FOR SHARE;
    SELECT d.c_8cb62046, d.c_523bf0a9 INTO dstatus, dmode FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_031d67ef;
    IF dstatus IS DISTINCT FROM 3 THEN RAISE EXCEPTION 'a physical event is recorded only for an approved document'; END IF;
    IF dmode IS DISTINCT FROM NEW.c_8f44c61c THEN RAISE EXCEPTION 'a physical event carries the mode of its document'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_1d6566ef BEFORE INSERT OR UPDATE OR DELETE ON t_bc40bf96 FOR EACH ROW EXECUTE FUNCTION f_02bf702f();
CREATE TRIGGER r_cc6be2fa BEFORE TRUNCATE ON t_bc40bf96 FOR EACH STATEMENT EXECUTE FUNCTION f_02bf702f();
REVOKE ALL ON TABLE t_bc40bf96 FROM PUBLIC;

-- the line rows: append-only; a line names a line of the event's OWN document and a position within the number of lines the event announced
CREATE FUNCTION f_12601094() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    edoc uuid; ecount integer; ldoc uuid;
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'physical event line records are append-only'; END IF;
    SELECT e.c_031d67ef, e.c_c3a47d14 INTO edoc, ecount FROM t_bc40bf96 e WHERE e.c_534cee87 = NEW.c_08c41cf1;
    SELECT l.c_84431fb3 INTO ldoc FROM t_33fca2e4 l WHERE l.c_57d9a479 = NEW.c_ba8e4cdf;
    IF edoc IS NULL THEN RAISE EXCEPTION 'a physical event line belongs to an existing event'; END IF;
    IF ldoc IS DISTINCT FROM edoc THEN RAISE EXCEPTION 'a physical event line names a line of the document of its event'; END IF;
    IF NEW.c_98e17048 > ecount THEN RAISE EXCEPTION 'a physical event line stays within the line count of its event'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_4ba7f628 BEFORE INSERT OR UPDATE OR DELETE ON t_061f78a4 FOR EACH ROW EXECUTE FUNCTION f_12601094();
CREATE TRIGGER r_f4752477 BEFORE TRUNCATE ON t_061f78a4 FOR EACH STATEMENT EXECUTE FUNCTION f_12601094();
REVOKE ALL ON TABLE t_061f78a4 FROM PUBLIC;

-- completeness at COMMIT: an event has exactly the number of lines it announced (positions 1..LineCount are unique by the primary key and bounded by the line guard), so a later transaction can never add a line
CREATE FUNCTION f_e9a89c7d() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF (SELECT count(*) FROM t_061f78a4 x WHERE x.c_08c41cf1 = NEW.c_534cee87) <> NEW.c_c3a47d14 THEN
        RAISE EXCEPTION 'a physical event has exactly the number of lines it announced';
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_fbdc4583 AFTER INSERT ON t_bc40bf96 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_e9a89c7d();

-- a document that has a physical event stays approved and keeps its material fields (D-051: no cancellation once a stock effect exists; no sending back to draft; no material edit). The event table is read, which is
-- race-free only at READ COMMITTED (the event insert holds the document row share-locked), so a change of status is refused at any other level.
CREATE FUNCTION f_447fc22d() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF OLD.c_8cb62046 = 3 AND (NEW.c_8cb62046 <> 3 OR NEW.c_b2463fae IS DISTINCT FROM OLD.c_b2463fae
       OR NEW.c_496bb3d6 IS DISTINCT FROM OLD.c_496bb3d6 OR NEW.c_e55881ff IS DISTINCT FROM OLD.c_e55881ff
       OR NEW.c_523bf0a9 IS DISTINCT FROM OLD.c_523bf0a9) THEN
        IF NEW.c_8cb62046 <> 3 AND current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'a status change of an approved document is written at READ COMMITTED only'; END IF;
        IF EXISTS (SELECT 1 FROM t_bc40bf96 e WHERE e.c_031d67ef = OLD.c_cceb8d4c) THEN
            RAISE EXCEPTION 'an approved document that has a physical event cannot leave the approved status or change a material field';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_a58530c5 BEFORE UPDATE ON t_04d17dc0 FOR EACH ROW EXECUTE FUNCTION f_447fc22d();
