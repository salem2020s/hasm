-- Migration 0051: the per-issued-line record of the commercial issue (Phase 3.13 S4d3-5e, plan docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md section S4d3-5e, owner decisions D-336, D-354 and D-363).
-- Forward-only and ADDITIVE: ONE new append-only table with its structural guard, ONE DEFERRED consistency check that judges only a row of the new feature, and ONE DEFERRED completeness check on the commercial physical event line table.
-- No existing function, trigger, constraint, table or row is replaced, dropped, read for change or modified; nothing is seeded and no existing issue is backfilled (a line WITHOUT a record is a line issued before this migration and is read as
-- issued on the company counter K, see the plan). NOTHING is added to the stock posting table and there is no marker table.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0051-issue-line-record.cjs (logical dictionary: CompanySchema.IssueLineRecord.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: one row per ISSUED commercial line (an outbound physical event line: a delivery line, or a direct-mode invoice line) that records WHERE the cost of the issue went: the stock document and its posting line, the issue journal (null for a
-- zero-cost issue, which books nothing), the cost holder account H (the company issue counter K, or the separate commercial counter KC), whether a reclassification of the cost is required later (reclass_required), the commercial accounting
-- mapping version used (only when a reclassification is required), the issued cost, the executed quantity, the recording time and the transaction id (used only to prove that the row was written in the transaction of its physical event).
-- The record is a FACT about an issue: it posts nothing, moves nothing and changes no journal. With the clearing disabled (production) every row names K and reclass_required false.
--
-- STRUCTURAL GUARDS of every row (BEFORE INSERT, one new function; the same function refuses UPDATE, DELETE and TRUNCATE):
--   * append-only: a row is never changed or removed by anybody;
--   * SAME TRANSACTION: a row is insertable only in the transaction that wrote the physical event row of its issued line (xmin of the event row equals the current transaction id, the precedent of 0022 and 0049; inside a savepoint
--     the xmin is a subtransaction id, so such a write is refused, fail closed) and its transaction id column equals the current transaction id;
--   * the event is an OUTBOUND event (kind 1) of the stock document named by the row, the row names an existing posting line of that document's stock posting, its journal is the journal of that posting, and its executed quantity is
--     the quantity of the event line; a row with a journal names a holder and a row without a journal names none, costs 0 and requires no reclassification (CHECK);
--   * reclass_required is false only when H is the company issue counter K of the accounting version the posting used; when it is true H is K or the commercial counter KC of that version, and the mapping version is named (CHECK, both ways).
-- CONSISTENCY at COMMIT (DEFERRED, ONLY for a row whose reclass_required is true, the new feature): its cost equals the amount of its stock posting line, and the cost of all rows of the stock document equals the debit of its journal on H
-- with no debit on any other account. For a row with reclass_required false the same facts are REPORTED by the derived checks of the later slices and never abort anything.
-- COMPLETENESS at COMMIT (DEFERRED, on the physical event line table): an event line of kind 1 (outbound ONLY; no inbound event is ever judged) whose stock document HAS a stock posting must have its record. An older build that approves a
-- commercial outbound document after this migration therefore fails closed at COMMIT, nothing persists and the approval can be retried, so NO post-migration issued line lacks a record. Fixtures that insert outbound events for stock documents
-- without a posting are not judged.

CREATE TABLE t_9afd6699 (
    c_43925449 uuid NOT NULL,
    c_dc801d06 integer NOT NULL,
    c_40f751b0 uuid NOT NULL,
    c_ce837b61 integer NOT NULL,
    c_f8b0f12c uuid NULL,
    c_23e19097 uuid NULL,
    c_10aa0d66 boolean NOT NULL,
    c_08b5fef5 uuid NULL,
    c_cb17faf4 numeric(28,6) NOT NULL,
    c_f6f7fa93 numeric(28,10) NOT NULL,
    c_43eaf991 timestamptz NOT NULL,
    c_945eb4b2 bigint NOT NULL DEFAULT txid_current(),
    CONSTRAINT k_33382abe PRIMARY KEY (c_43925449, c_dc801d06),
    CONSTRAINT k_b89bee3d UNIQUE (c_40f751b0, c_ce837b61),
    CONSTRAINT k_68e7dcb3 FOREIGN KEY (c_43925449, c_dc801d06) REFERENCES t_061f78a4 (c_08c41cf1, c_98e17048),
    CONSTRAINT k_fbdc6e6f FOREIGN KEY (c_40f751b0) REFERENCES t_e92d29e5 (c_9a59d13e),
    CONSTRAINT k_83d3e88e FOREIGN KEY (c_f8b0f12c) REFERENCES t_f3158869 (c_14f317c6),
    CONSTRAINT k_01b8e84f FOREIGN KEY (c_23e19097) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_14d19ee1 FOREIGN KEY (c_08b5fef5) REFERENCES t_a783eb36 (c_e2afaeeb),
    CONSTRAINT k_7e6c2784 CHECK (
        c_dc801d06 BETWEEN 1 AND 10000 AND c_ce837b61 >= 1
        AND c_cb17faf4 >= 0 AND c_f6f7fa93 > 0
        AND ((c_f8b0f12c IS NULL) = (c_23e19097 IS NULL))
        AND (c_f8b0f12c IS NOT NULL OR (c_cb17faf4 = 0 AND NOT c_10aa0d66))
        AND (c_10aa0d66 = (c_08b5fef5 IS NOT NULL))
    )
);
CREATE INDEX k_c6d8e377 ON t_9afd6699 (c_f8b0f12c);

CREATE FUNCTION f_fbe572b5() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    ekind smallint; esd uuid; equantity numeric;
    pid uuid; pjournal uuid; pversion uuid;
    k uuid; kc uuid;
BEGIN
    IF TG_LEVEL = 'STATEMENT' OR TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'issue line records are append-only'; END IF;
    IF NEW.c_945eb4b2 <> txid_current() THEN RAISE EXCEPTION 'an issue line record carries the id of the transaction that writes it'; END IF;
    SELECT e.c_430d5c31, e.c_88eac513 INTO ekind, esd
      FROM t_bc40bf96 e
     WHERE e.c_534cee87 = NEW.c_43925449 AND e.xmin::text = (txid_current() & 4294967295)::text;
    IF NOT FOUND THEN RAISE EXCEPTION 'an issue line record is written only in the transaction that wrote its physical event'; END IF;
    IF ekind IS DISTINCT FROM 1 OR esd IS DISTINCT FROM NEW.c_40f751b0 THEN RAISE EXCEPTION 'an issue line record belongs to an outbound event of its stock document'; END IF;
    SELECT l.c_4edc86fb INTO equantity FROM t_061f78a4 l
     WHERE l.c_08c41cf1 = NEW.c_43925449 AND l.c_98e17048 = NEW.c_dc801d06;
    IF equantity IS DISTINCT FROM NEW.c_f6f7fa93 THEN RAISE EXCEPTION 'the executed quantity of an issue line record is the quantity of its event line'; END IF;
    SELECT p.c_fc71418e, p.c_d667f7a4, p.c_fa7b9500 INTO pid, pjournal, pversion
      FROM t_4d4b251f p WHERE p.c_eb889fd0 = NEW.c_40f751b0;
    IF NOT FOUND THEN RAISE EXCEPTION 'an issue line record names a document that has a stock posting'; END IF;
    IF NOT EXISTS (SELECT 1 FROM t_7eb4c679 x WHERE x.c_ecf9865c = pid AND x.c_8c33b614 = NEW.c_ce837b61) THEN
        RAISE EXCEPTION 'an issue line record names a line of the stock posting';
    END IF;
    IF NEW.c_f8b0f12c IS DISTINCT FROM pjournal THEN RAISE EXCEPTION 'the journal of an issue line record is the journal of its stock posting'; END IF;
    IF NEW.c_23e19097 IS NOT NULL THEN
        SELECT v.c_1661ba21, v.c_1d561106 INTO k, kc
          FROM t_a78f5224 v WHERE v.c_3bffe448 = pversion;
        IF NEW.c_23e19097 IS DISTINCT FROM k
           AND NOT (NEW.c_10aa0d66 AND kc IS NOT NULL AND NEW.c_23e19097 = kc) THEN
            RAISE EXCEPTION 'the cost holder is the company issue counter, or the commercial issue counter when a reclassification is required';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_2f14a4fd BEFORE INSERT OR UPDATE OR DELETE ON t_9afd6699 FOR EACH ROW EXECUTE FUNCTION f_fbe572b5();
CREATE TRIGGER r_809c7eca BEFORE TRUNCATE ON t_9afd6699 FOR EACH STATEMENT EXECUTE FUNCTION f_fbe572b5();
REVOKE ALL ON TABLE t_9afd6699 FROM PUBLIC;

-- CONSISTENCY at COMMIT, only for a row of the new feature (reclass_required true; the WHEN clause means no other row ever runs it)
CREATE FUNCTION f_3af510b2() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    pid uuid; amount numeric; recorded numeric; debit_holder numeric; debit_other numeric;
BEGIN
    SELECT p.c_fc71418e INTO pid FROM t_4d4b251f p WHERE p.c_eb889fd0 = NEW.c_40f751b0;
    SELECT x.c_ea5e66bd INTO amount FROM t_7eb4c679 x WHERE x.c_ecf9865c = pid AND x.c_8c33b614 = NEW.c_ce837b61;
    IF amount IS DISTINCT FROM NEW.c_cb17faf4 THEN RAISE EXCEPTION 'the cost of a reclass-required issue line record equals the amount of its stock posting line'; END IF;
    SELECT COALESCE(sum(r.c_cb17faf4), 0) INTO recorded FROM t_9afd6699 r WHERE r.c_40f751b0 = NEW.c_40f751b0;
    SELECT COALESCE(sum(j.c_c560d388) FILTER (WHERE j.c_e6bfb072 = NEW.c_23e19097), 0),
           COALESCE(sum(j.c_c560d388) FILTER (WHERE j.c_e6bfb072 <> NEW.c_23e19097), 0) INTO debit_holder, debit_other
      FROM t_783c8d98 j WHERE j.c_39596059 = NEW.c_f8b0f12c;
    IF debit_other <> 0 OR debit_holder <> recorded THEN
        RAISE EXCEPTION 'the cost recorded for a reclass-required issue equals the debit of its journal on the cost holder';
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_81b3fe55 AFTER INSERT ON t_9afd6699 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
    WHEN (NEW.c_10aa0d66) EXECUTE FUNCTION f_3af510b2();

-- COMPLETENESS at COMMIT on the physical event line table: an OUTBOUND (kind 1) event line whose stock document has a stock posting must have its issue line record
CREATE FUNCTION f_fe27b012() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    ekind smallint; esd uuid;
BEGIN
    SELECT e.c_430d5c31, e.c_88eac513 INTO ekind, esd FROM t_bc40bf96 e WHERE e.c_534cee87 = NEW.c_08c41cf1;
    IF ekind = 1
       AND EXISTS (SELECT 1 FROM t_4d4b251f p WHERE p.c_eb889fd0 = esd)
       AND NOT EXISTS (SELECT 1 FROM t_9afd6699 r WHERE r.c_43925449 = NEW.c_08c41cf1 AND r.c_dc801d06 = NEW.c_98e17048) THEN
        RAISE EXCEPTION 'an issued outbound event line has its issue line record';
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_edb6e589 AFTER INSERT ON t_061f78a4 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_fe27b012();
