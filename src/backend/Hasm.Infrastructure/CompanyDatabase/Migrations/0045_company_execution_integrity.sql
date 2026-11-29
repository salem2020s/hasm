-- Migration 0045: execution integrity of commercial documents (Phase 3.13 slice S3g, guards G0 to G6 of docs/PHASE-3.13-D272-INVARIANT-DESIGN.md section 6.1). Forward-only and ADDITIVE: ONE new column with its guards on the
-- commercial document table, TWO new tables, new guard functions and triggers on the link, physical event, event line and stock posting reversal tables; no existing function is dropped or replaced (the 0028, 0029, 0030, 0039
-- and 0044 functions are untouched), no existing row is read or modified, nothing is seeded. Opaque physical names (D-029) generated deterministically by tools/schema/company-0045-execution-integrity.cjs (logical
-- dictionary: CompanySchema.ExecutionIntegrity.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: the DATABASE side of the invariant "every physically delivered quantity generates exactly one inventory movement" (D-273). NOTHING in the application writes a role, a type role or a line source yet
-- (slice 3.13-S3h wires them), so every document has PhysicalRole 0 and the guards are INERT: the link, event line, event and approval guards apply only when at least one participating document has a role other than 0
-- (a pair of role 0 documents, an event of a role 0 document and a role 0 approval behave exactly as before this migration); G6 (stock posting reversal) is NOT role-gated: it refuses whenever a physical event names the posting's stock document
-- (no production event exists); a document of role 0 writes no type role row. Company mode policy (G7, owner question OQ-3) is NOT part of this migration and nothing here
-- depends on a default mode.
-- Roles: 0 none (orders, quotations, legacy), 1 invoice-like (executing when its mode is direct 1; COVERED by deliveries when its mode is separate 2), 2 delivery or receipt (separate mode only: a CHECK), 3 return.
-- Executing = role 2, or role 1 with mode 1. Stock-bearing line = the item type of its item is goods (1).
-- Invariants enforced by PostgreSQL:
--   * a document keeps its role (immutable), a role of 2 only with the separate mode (CHECK), and every document of one type carries the role of that type (CommercialTypeRole: append-only; its primary key serialises two
--     concurrent first documents of a type, the second waits on the unique index and then compares: no lock-free read decides);
--   * G0 a link joins lines of the same item and the same unit (kinds 1, 2, 3); G2 no link between two executing documents (kinds 1, 2), kind 4 never touches an executing document, a separate-mode invoice is covered only by
--     executing source lines, a return (kind 3) names an executing source line and a role 3 return document; G3 the links from a NON-executing source line (an order) into executing documents never exceed its quantity
--     minus its short-closed quantity; G4 invoicing from an executing line: invoiced + new + returned <= executed (insert-time rule, not fired by a return); all take the 0030 lock order (documents FOR SHARE in id order, then
--     lines FOR NO KEY UPDATE in id order) so concurrent links serialise on the line and never deadlock with a link, short close or document edit; any isolation level other than READ COMMITTED is refused;
--   * G1 an outbound or inbound event line carries the WHOLE quantity of its document line and a document line has at most one such event line across all events of its document;
--   * G5 at COMMIT (DEFERRED constraint trigger on the transition to approved) an executing document has an event line with its whole quantity for every stock-bearing line; a separate-mode invoice has no event and every
--     stock-bearing line is covered by links from executing source lines of the same item and unit to exactly its quantity (delivery-first, OQ-1); an event is refused outright for a separate-mode invoice;
--   * G6 a stock posting whose stock document is named by a physical event cannot be reversed as a stock document;
--   * CommercialLineSource (the pre-approval relationship) is written and removed only while its target document is a draft (the target row is share-locked), never changed, never truncated; it is not a link and not a
--     reservation: no derived quantity reads it.

ALTER TABLE t_04d17dc0 ADD COLUMN c_5ac883b2 smallint NOT NULL DEFAULT 0;
ALTER TABLE t_04d17dc0 ADD CONSTRAINT k_aaef1b37 CHECK (c_5ac883b2 IN (0, 1, 2, 3) AND (c_5ac883b2 <> 2 OR c_523bf0a9 = 2));

CREATE TABLE t_b26373bd (
    c_d710a72e varchar(40) NOT NULL,
    c_52910932 smallint NOT NULL,
    c_6068ba62 timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT k_30b473c9 PRIMARY KEY (c_d710a72e),
    CONSTRAINT k_f70a47f3 CHECK (c_52910932 IN (0, 1, 2, 3))
);

CREATE FUNCTION f_4899d82a() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'type roles are append-only'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_b4732cc3 BEFORE INSERT OR UPDATE OR DELETE ON t_b26373bd FOR EACH ROW EXECUTE FUNCTION f_4899d82a();
CREATE TRIGGER r_c0de8c93 BEFORE TRUNCATE ON t_b26373bd FOR EACH STATEMENT EXECUTE FUNCTION f_4899d82a();
REVOKE ALL ON TABLE t_b26373bd FROM PUBLIC;

-- every document with a role carries the role of its type: the first document with a role other than 0 fixes it (INSERT ... ON CONFLICT DO NOTHING waits for a concurrent first insert of the same type to commit or abort),
-- later documents compare. A document with role 0 writes NOTHING here (so a type that never has a role stays out of the table and the migration stays inert); it is only refused when its type already has another role.
-- A reader that cannot see the row (another isolation level) finds NULL and refuses: fail closed.
CREATE FUNCTION f_1a9f1b60() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    trole smallint;
BEGIN
    IF NEW.c_5ac883b2 <> 0 THEN
        INSERT INTO t_b26373bd (c_d710a72e, c_52910932) VALUES (NEW.c_56e38e95, NEW.c_5ac883b2) ON CONFLICT (c_d710a72e) DO NOTHING;
    END IF;
    SELECT t.c_52910932 INTO trole FROM t_b26373bd t WHERE t.c_d710a72e = NEW.c_56e38e95;
    IF trole IS NOT NULL AND trole IS DISTINCT FROM NEW.c_5ac883b2 THEN RAISE EXCEPTION 'a document carries the physical role of its type'; END IF;
    IF trole IS NULL AND NEW.c_5ac883b2 <> 0 THEN RAISE EXCEPTION 'the physical role of the type cannot be determined'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_256a08a4 BEFORE INSERT ON t_04d17dc0 FOR EACH ROW EXECUTE FUNCTION f_1a9f1b60();

CREATE FUNCTION f_e1ee4dec() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.c_5ac883b2 IS DISTINCT FROM OLD.c_5ac883b2 THEN RAISE EXCEPTION 'the physical role of a document never changes'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_a52127a8 BEFORE UPDATE ON t_04d17dc0 FOR EACH ROW EXECUTE FUNCTION f_e1ee4dec();

CREATE TABLE t_25aa6c78 (
    c_add2f820 uuid NOT NULL DEFAULT gen_random_uuid(),
    c_157f82e3 uuid NOT NULL,
    c_61957c88 integer NOT NULL,
    c_a235bd0e uuid NOT NULL,
    c_c47985bc smallint NOT NULL,
    c_21deb766 numeric(28,10) NOT NULL,
    c_1ff17a1f uuid NOT NULL,
    c_2f5ed8ab timestamptz NOT NULL,
    CONSTRAINT k_70e3f01a PRIMARY KEY (c_add2f820),
    CONSTRAINT k_f92fbde4 FOREIGN KEY (c_157f82e3) REFERENCES t_04d17dc0 (c_cceb8d4c),
    CONSTRAINT k_7c5d5c56 FOREIGN KEY (c_a235bd0e) REFERENCES t_33fca2e4 (c_57d9a479),
    CONSTRAINT k_6550cd21 CHECK (c_61957c88 BETWEEN 1 AND 10000 AND c_c47985bc IN (1, 2, 3) AND c_21deb766 > 0 AND c_21deb766 < 1000000000)
);
CREATE UNIQUE INDEX k_d0190f92 ON t_25aa6c78 (c_157f82e3, c_61957c88, c_a235bd0e, c_c47985bc);
CREATE INDEX k_c74e6283 ON t_25aa6c78 (c_a235bd0e);

-- a line source is written and removed (draft lines are replaced by DELETE and INSERT, D-055) only while its target document is a draft; the target row is share-locked first, so a concurrent submit waits and sees the row
CREATE FUNCTION f_4fb62f70() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    tdoc uuid; tstatus smallint;
BEGIN
    IF TG_OP NOT IN ('INSERT', 'DELETE') THEN RAISE EXCEPTION 'line sources are never changed'; END IF;
    IF TG_OP = 'INSERT' THEN tdoc := NEW.c_157f82e3; ELSE tdoc := OLD.c_157f82e3; END IF;
    PERFORM 1 FROM t_04d17dc0 d WHERE d.c_cceb8d4c = tdoc FOR SHARE;
    SELECT d.c_8cb62046 INTO tstatus FROM t_04d17dc0 d WHERE d.c_cceb8d4c = tdoc;
    IF tstatus IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'line sources are written and removed only while the target document is a draft'; END IF;
    IF TG_OP = 'INSERT' THEN RETURN NEW; END IF;
    RETURN OLD;
END;
$$;
CREATE TRIGGER r_326fa370 BEFORE INSERT OR UPDATE OR DELETE ON t_25aa6c78 FOR EACH ROW EXECUTE FUNCTION f_4fb62f70();
CREATE TRIGGER r_6d7b468c BEFORE TRUNCATE ON t_25aa6c78 FOR EACH STATEMENT EXECUTE FUNCTION f_4fb62f70();
REVOKE ALL ON TABLE t_25aa6c78 FROM PUBLIC;

-- G0, G2, G3 and G4 on every new link. Lock order of 0030 (the two documents FOR SHARE in id order, then the two lines FOR NO KEY UPDATE in id order, BEFORE any sum is read). A pair of role 0 documents is not judged (inert).
CREATE FUNCTION f_08559064() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    frole smallint; fmode smallint; trole smallint; tmode smallint; fexec boolean; texec boolean;
    fitem uuid; funit uuid; fqty numeric; titem uuid; tunit uuid; used numeric; closed numeric; executed numeric; invoiced numeric; returned numeric;
BEGIN
    PERFORM 1 FROM t_04d17dc0 d WHERE d.c_cceb8d4c IN (NEW.c_dcc9ea43, NEW.c_991145c6) ORDER BY d.c_cceb8d4c FOR SHARE;
    SELECT d.c_5ac883b2, d.c_523bf0a9 INTO frole, fmode FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_dcc9ea43;
    SELECT d.c_5ac883b2, d.c_523bf0a9 INTO trole, tmode FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_991145c6;
    IF COALESCE(frole, 0) = 0 AND COALESCE(trole, 0) = 0 THEN RETURN NEW; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'a link of an executing document is written at READ COMMITTED only'; END IF;
    PERFORM 1 FROM t_33fca2e4 l WHERE l.c_57d9a479 IN (NEW.c_e817adff, NEW.c_8702ed66) ORDER BY l.c_57d9a479 FOR NO KEY UPDATE;
    SELECT l.c_48ec30ff, l.c_fec3491f, l.c_30743cc1 INTO fitem, funit, fqty FROM t_33fca2e4 l WHERE l.c_57d9a479 = NEW.c_e817adff;
    SELECT l.c_48ec30ff, l.c_fec3491f INTO titem, tunit FROM t_33fca2e4 l WHERE l.c_57d9a479 = NEW.c_8702ed66;
    fexec := frole = 2 OR (frole = 1 AND fmode = 1);
    texec := trole = 2 OR (trole = 1 AND tmode = 1);
    -- G0: the same item and the same unit (a defined unit conversion would be a later additive guard)
    IF NEW.c_9c158568 IN (1, 2, 3) AND (fitem IS DISTINCT FROM titem OR funit IS DISTINCT FROM tunit) THEN RAISE EXCEPTION 'a link joins lines of the same item and the same unit'; END IF;
    -- G2: no link between two executing documents; an amendment never touches an executing document; a separate-mode invoice is covered by executing sources; a return names an executing source and a return document
    IF NEW.c_9c158568 IN (1, 2) AND fexec AND texec THEN RAISE EXCEPTION 'a link never joins two executing documents'; END IF;
    IF NEW.c_9c158568 = 4 AND (fexec OR texec) THEN RAISE EXCEPTION 'an amendment never touches an executing document'; END IF;
    IF NEW.c_9c158568 = 2 AND trole = 1 AND tmode = 2 AND NOT fexec THEN RAISE EXCEPTION 'a separate-mode invoice is covered by an executing source only'; END IF;
    IF NEW.c_9c158568 = 3 AND (NOT fexec OR trole IS DISTINCT FROM 3) THEN RAISE EXCEPTION 'a return names an executing source line and a return document'; END IF;
    -- G3: the links of a non-executing source line (an order) into executing documents never exceed its quantity minus its short-closed quantity (the source line is locked: concurrent links serialise here)
    IF NEW.c_9c158568 IN (1, 2) AND NOT fexec AND texec THEN
        SELECT COALESCE(sum(k.c_b7e71c2d), 0) INTO used FROM t_9551bdbe k JOIN t_04d17dc0 d ON d.c_cceb8d4c = k.c_991145c6
            WHERE k.c_e817adff = NEW.c_e817adff AND k.c_9c158568 IN (1, 2) AND (d.c_5ac883b2 = 2 OR (d.c_5ac883b2 = 1 AND d.c_523bf0a9 = 1));
        SELECT COALESCE(sum(s.c_f61604f4), 0) INTO closed FROM t_b5c52137 s WHERE s.c_b96809d6 = NEW.c_e817adff;
        IF used + NEW.c_b7e71c2d > fqty - closed THEN RAISE EXCEPTION 'the executions of a source line never exceed its quantity minus its short-closed quantity'; END IF;
    END IF;
    -- G4: invoicing from an executing line: invoiced + new + returned <= executed (not fired by a return, so a return of goods already invoiced stays allowed)
    IF NEW.c_9c158568 = 2 AND fexec THEN
        SELECT COALESCE(sum(x.c_4edc86fb), 0) INTO executed FROM t_061f78a4 x JOIN t_bc40bf96 e ON e.c_534cee87 = x.c_08c41cf1
            WHERE x.c_ba8e4cdf = NEW.c_e817adff AND e.c_430d5c31 IN (1, 2);
        SELECT COALESCE(sum(k.c_b7e71c2d), 0) INTO invoiced FROM t_9551bdbe k WHERE k.c_e817adff = NEW.c_e817adff AND k.c_9c158568 = 2;
        SELECT COALESCE(sum(k.c_b7e71c2d), 0) INTO returned FROM t_9551bdbe k WHERE k.c_e817adff = NEW.c_e817adff AND k.c_9c158568 = 3;
        IF invoiced + NEW.c_b7e71c2d + returned > executed THEN RAISE EXCEPTION 'invoiced plus returned quantity never exceeds the executed quantity'; END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_6121f942 BEFORE INSERT ON t_9551bdbe FOR EACH ROW EXECUTE FUNCTION f_08559064();

-- an event of a separate-mode invoice is refused outright (I2: the invoice executes nothing, its deliveries do)
CREATE FUNCTION f_be39d972() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    drole smallint; dmode smallint;
BEGIN
    SELECT d.c_5ac883b2, d.c_523bf0a9 INTO drole, dmode FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_031d67ef;
    IF drole = 1 AND dmode = 2 THEN RAISE EXCEPTION 'a separate-mode invoice has no physical event'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_8651bfce BEFORE INSERT ON t_bc40bf96 FOR EACH ROW EXECUTE FUNCTION f_be39d972();

-- G1: an outbound or inbound event line of a document with a role carries the WHOLE quantity of its document line, and a document line has at most one such event line across all events of its document. The document line is
-- locked FOR NO KEY UPDATE first (two direct inserts hold the event document lock only FOR SHARE), so two concurrent events for one line serialise here.
CREATE FUNCTION f_cad04e08() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    edoc uuid; ekind smallint; drole smallint; ldoc uuid; lqty numeric;
BEGIN
    SELECT e.c_031d67ef, e.c_430d5c31 INTO edoc, ekind FROM t_bc40bf96 e WHERE e.c_534cee87 = NEW.c_08c41cf1;
    SELECT d.c_5ac883b2 INTO drole FROM t_04d17dc0 d WHERE d.c_cceb8d4c = edoc;
    IF edoc IS NULL OR ekind NOT IN (1, 2) OR COALESCE(drole, 0) = 0 THEN RETURN NEW; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'an event line of an executing document is written at READ COMMITTED only'; END IF;
    PERFORM 1 FROM t_33fca2e4 l WHERE l.c_57d9a479 = NEW.c_ba8e4cdf FOR NO KEY UPDATE;
    SELECT l.c_84431fb3, l.c_30743cc1 INTO ldoc, lqty FROM t_33fca2e4 l WHERE l.c_57d9a479 = NEW.c_ba8e4cdf;
    IF ldoc IS DISTINCT FROM edoc THEN RETURN NEW; END IF;
    IF NEW.c_4edc86fb <> lqty THEN RAISE EXCEPTION 'an event line carries the whole quantity of its document line'; END IF;
    IF EXISTS (SELECT 1 FROM t_061f78a4 x JOIN t_bc40bf96 e2 ON e2.c_534cee87 = x.c_08c41cf1
               WHERE x.c_ba8e4cdf = NEW.c_ba8e4cdf AND e2.c_430d5c31 IN (1, 2)) THEN
        RAISE EXCEPTION 'a document line has at most one executing event line';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_ece4f770 BEFORE INSERT ON t_061f78a4 FOR EACH ROW EXECUTE FUNCTION f_cad04e08();

-- G5: completeness at COMMIT of the transition to approved (a DEFERRED constraint trigger, so the events and links the approving transaction writes after the status change are all visible)
CREATE FUNCTION f_854f3af9() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.c_5ac883b2 IN (0, 3) THEN RETURN NULL; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'the approval of an executing document is committed at READ COMMITTED only'; END IF;
    IF NEW.c_5ac883b2 = 2 OR NEW.c_523bf0a9 = 1 THEN
        IF EXISTS (SELECT 1 FROM t_33fca2e4 l JOIN t_2f2a7184 i ON i.c_be51f22e = l.c_48ec30ff
                   WHERE l.c_84431fb3 = NEW.c_cceb8d4c AND i.c_74e6031c = 1
                     AND NOT EXISTS (SELECT 1 FROM t_061f78a4 x JOIN t_bc40bf96 e ON e.c_534cee87 = x.c_08c41cf1
                                     WHERE e.c_031d67ef = NEW.c_cceb8d4c AND e.c_430d5c31 IN (1, 2)
                                       AND x.c_ba8e4cdf = l.c_57d9a479 AND x.c_4edc86fb = l.c_30743cc1)) THEN
            RAISE EXCEPTION 'an approved executing document has an event line with its whole quantity for every stock line';
        END IF;
    ELSE
        IF EXISTS (SELECT 1 FROM t_bc40bf96 e WHERE e.c_031d67ef = NEW.c_cceb8d4c) THEN
            RAISE EXCEPTION 'a separate-mode invoice has no physical event';
        END IF;
        IF EXISTS (SELECT 1 FROM t_33fca2e4 l JOIN t_2f2a7184 i ON i.c_be51f22e = l.c_48ec30ff
                   WHERE l.c_84431fb3 = NEW.c_cceb8d4c AND i.c_74e6031c = 1
                     AND l.c_30743cc1 <> COALESCE((SELECT sum(k.c_b7e71c2d) FROM t_9551bdbe k
                                JOIN t_04d17dc0 sd ON sd.c_cceb8d4c = k.c_dcc9ea43
                                JOIN t_33fca2e4 sl ON sl.c_57d9a479 = k.c_e817adff
                                WHERE k.c_8702ed66 = l.c_57d9a479 AND k.c_9c158568 = 2
                                  AND (sd.c_5ac883b2 = 2 OR (sd.c_5ac883b2 = 1 AND sd.c_523bf0a9 = 1))
                                  AND sl.c_48ec30ff = l.c_48ec30ff AND sl.c_fec3491f = l.c_fec3491f), 0)) THEN
            RAISE EXCEPTION 'a separate-mode invoice is covered by executing source lines for the whole quantity of every stock line';
        END IF;
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_51b8b930 AFTER UPDATE ON t_04d17dc0 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
    WHEN (OLD.c_8cb62046 IS DISTINCT FROM 3 AND NEW.c_8cb62046 = 3) EXECUTE FUNCTION f_854f3af9();

-- G6: a stock posting whose stock document is named by a physical event is owned by a commercial document and is not reversed as a stock document
CREATE FUNCTION f_2dcc5f1c() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM t_4d4b251f p JOIN t_bc40bf96 e ON e.c_88eac513 = p.c_eb889fd0
               WHERE p.c_fc71418e = NEW.c_005e3448) THEN
        RAISE EXCEPTION 'a stock posting owned by a commercial document is not reversed as a stock document';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_9b7461cd BEFORE INSERT ON t_233a2574 FOR EACH ROW EXECUTE FUNCTION f_2dcc5f1c();
