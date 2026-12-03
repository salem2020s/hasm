-- Migration 0052: the accounting event record of the commercial cost of goods sold reclassification and the late-link guard (Phase 3.13 S4d3-5g, plan docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md section S4d3-5g, owner decisions D-336, D-354 and D-372).
-- Forward-only and ADDITIVE: TWO new append-only tables with their structural guards, ONE DEFERRED completeness-and-amount check on both, and ONE new BEFORE INSERT trigger on the document link table (the late-link guard).
-- No existing function, trigger, constraint, table or row is replaced, dropped, read for change or modified; nothing is seeded and nothing is backfilled. Nothing writes to these tables yet (production behaviour is unchanged).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0052-accounting-event-record.cjs (logical dictionary: CompanySchema.AccountingEventRecord.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (1): the ACCOUNTING EVENT RECORD, DESIGNED FOR RE-CREATION (decision OQ-7 of D-336: a cancelled reclassification journal frees its key and a permissioned operation re-creates it). A HEADER row per ATTEMPT: the document that carries the
-- event, the event kind (1 = cost of goods sold), the event key (commdoc:<document>:accounting:cogs), the attempt number, the commercial accounting mapping version used, the account K the cost is reclassified from and the account C it is
-- reclassified to, the reclassification journal, the recording time and the transaction id (used only to prove same-transaction writes). UNIQUE per (document, event kind, attempt); attempts are CONTIGUOUS from 1. Attribution LINES (the issued
-- delivery or invoice line, the invoice or return link when there is one, the quantity, the K amount, the other amount and the final flag) belong to exactly one attempt. The record is a FACT about a reclassification: it posts nothing and moves nothing.
-- STRUCTURAL GUARDS of every header (BEFORE INSERT, one new function; the same function refuses UPDATE, DELETE and TRUNCATE):
--   * append-only: a row is never changed or removed by anybody (the cancelled attempt stays as history);
--   * the ATTEMPT GUARD takes its lock FIRST (the document row FOR UPDATE, before the maximum attempt is read) and is judged at READ COMMITTED only (a snapshot older than the lock could miss a concurrent attempt): attempt n+1 is allowed only
--     when the journal of attempt n is CANCELLED (a Reversed journal keeps its key and allows no new attempt), so exactly one LIVE record (journal not cancelled) exists per (document, event kind); a concurrent second attempt waits for the lock and
--     then finds the new maximum, so attempts stay contiguous;
--   * the journal exists, carries the event key and is not itself cancelled or reversed;
--   * M-6: every issued (outbound, kind 1, with a stock posting) event line of the document has its issue line record of migration 0051, so a reclassification with no issue line record (a writer defect) cannot exist.
-- STRUCTURAL GUARDS of every attribution line (BEFORE INSERT, one new function; the same function refuses UPDATE, DELETE and TRUNCATE): append-only; written ONLY in the transaction that wrote its header (xmin of the header row equals the current
-- transaction id, the precedent of 0022, 0049 and 0051: a later transaction cannot add a line to a decided record); the issued line is an outbound (kind 1) event line, of the document of the record when there is no link; a link, when named, is an
-- invoice or return link (kind 2 or 3) INTO the document of the record that leaves the document line of the issued event line.
-- CHECK AT COMMIT (DEFERRED, on the header and on every line, one new function): the record has attribution lines; its journal carries the event key; the journal is balanced; and the attribution amounts (K amount plus other amount, all lines of the
-- attempt) equal the debit total of ITS journal. Checking after the last line means SET CONSTRAINTS ALL IMMEDIATE can only move the check, never skip it.
--
-- WHAT THIS IS (2): the LATE-LINK GUARD, the ONLY new trigger on a legacy table (the document link table). A NEW function and a NEW BEFORE INSERT trigger; the 0030 and 0045 functions are not replaced and their triggers are not touched. For an
-- Invoices (kind 2) link ONLY (kinds 1, 3 and 4 are never judged, and take no lock here) it refuses the link when (clause 1) the invoice document has a LIVE accounting event record (a record whose journal is not cancelled), or (clause 2) the
-- invoice has a journal under commdoc:<id>:accounting:revenue that is not cancelled AND its stored flow mode is separate (shape 2). Both clauses read STORED facts only and never derive the carrier rule in SQL. Same lock order as 0030 and 0045
-- (the two documents FOR SHARE in id order, then the two lines FOR NO KEY UPDATE in id order, BEFORE anything is read), read-only afterwards, so the result does not depend on the firing order of the BEFORE INSERT triggers of the table (0030, 0039, 0045 and this one).
-- No isolation rule is repeated here: the 0039 trigger of the link table already refuses every link at any isolation level other than READ COMMITTED, for every pair, so this guard only ever reads at READ COMMITTED.
-- Clause 1 cannot fire while no record exists. Clause 2 depends only on stored journals and the flow mode; no production flow writes a journal under the revenue key (production registers no accounting effect), so nothing possible in production today is
-- refused; every legacy link kind 1 to 4 is accepted and so is a link into an invoice of invoice-based or direct mode, or into a separate-mode invoice that has no revenue journal.

CREATE TABLE t_00ad82e5 (
    c_0560809f uuid NOT NULL,
    c_53c6d71d smallint NOT NULL,
    c_6ee2c8f7 integer NOT NULL,
    c_c75bc7c5 varchar(100) NOT NULL,
    c_3312e12f uuid NOT NULL,
    c_5b89f5a6 uuid NOT NULL,
    c_b4722f70 uuid NOT NULL,
    c_0f124fb2 uuid NOT NULL,
    c_b2f8f384 timestamptz NOT NULL,
    c_5efe67e5 bigint NOT NULL DEFAULT txid_current(),
    CONSTRAINT k_cfbef68e PRIMARY KEY (c_0560809f, c_53c6d71d, c_6ee2c8f7),
    CONSTRAINT k_70c9f507 UNIQUE (c_0f124fb2),
    CONSTRAINT k_61b0db2b FOREIGN KEY (c_0560809f) REFERENCES t_04d17dc0 (c_cceb8d4c),
    CONSTRAINT k_b21fdb88 FOREIGN KEY (c_3312e12f) REFERENCES t_a783eb36 (c_e2afaeeb),
    CONSTRAINT k_b3ab3a0d FOREIGN KEY (c_5b89f5a6) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_7ee3c791 FOREIGN KEY (c_b4722f70) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_3f5da13a FOREIGN KEY (c_0f124fb2) REFERENCES t_f3158869 (c_14f317c6),
    CONSTRAINT k_bea09997 CHECK (
        c_53c6d71d = 1 AND c_6ee2c8f7 >= 1
        AND c_5b89f5a6 <> c_b4722f70
        AND c_c75bc7c5 = 'commdoc:' || c_0560809f::text || ':accounting:cogs'
    )
);

CREATE TABLE t_e5ff4bdf (
    c_2c35ed0c uuid NOT NULL,
    c_099fa18d smallint NOT NULL,
    c_2d989ef6 integer NOT NULL,
    c_435e5fca integer NOT NULL,
    c_c2ae8a59 uuid NOT NULL,
    c_41295eda integer NOT NULL,
    c_46594af3 uuid NULL,
    c_5874d74f numeric(28,10) NOT NULL,
    c_34838375 numeric(28,6) NOT NULL,
    c_f674e9fd numeric(28,6) NOT NULL,
    c_1f9a6576 boolean NOT NULL,
    c_340551d2 bigint NOT NULL DEFAULT txid_current(),
    CONSTRAINT k_25582515 PRIMARY KEY (c_2c35ed0c, c_099fa18d, c_2d989ef6, c_435e5fca),
    CONSTRAINT k_0b44edfe FOREIGN KEY (c_2c35ed0c, c_099fa18d, c_2d989ef6) REFERENCES t_00ad82e5 (c_0560809f, c_53c6d71d, c_6ee2c8f7),
    CONSTRAINT k_c3bd9b20 FOREIGN KEY (c_c2ae8a59, c_41295eda) REFERENCES t_061f78a4 (c_08c41cf1, c_98e17048),
    CONSTRAINT k_51d97740 FOREIGN KEY (c_46594af3) REFERENCES t_9551bdbe (c_7a1c8993),
    CONSTRAINT k_5e9aac92 CHECK (
        c_435e5fca BETWEEN 1 AND 10000 AND c_41295eda BETWEEN 1 AND 10000
        AND c_5874d74f > 0 AND c_34838375 >= 0 AND c_f674e9fd >= 0
    )
);
CREATE UNIQUE INDEX k_ffa25eff ON t_e5ff4bdf (c_2c35ed0c, c_099fa18d, c_2d989ef6, c_c2ae8a59, c_41295eda, COALESCE(c_46594af3, '00000000-0000-0000-0000-000000000000'::uuid));
CREATE INDEX k_dec1ea09 ON t_e5ff4bdf (c_c2ae8a59, c_41295eda);
CREATE INDEX k_16f5732e ON t_e5ff4bdf (c_46594af3);

-- the HEADER guard: append-only, same transaction id, READ COMMITTED, the attempt guard (LOCK FIRST), the journal, and M-6
CREATE FUNCTION f_dd07c6ca() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    maxn integer; pstatus smallint; jkey varchar; jstatus smallint;
BEGIN
    IF TG_LEVEL = 'STATEMENT' OR TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'accounting event records are append-only'; END IF;
    IF NEW.c_5efe67e5 <> txid_current() THEN RAISE EXCEPTION 'an accounting event record carries the id of the transaction that writes it'; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'an accounting event record is written at READ COMMITTED only'; END IF;
    PERFORM 1 FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_0560809f FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'an accounting event record names an existing document'; END IF;
    SELECT max(r.c_6ee2c8f7) INTO maxn FROM t_00ad82e5 r
     WHERE r.c_0560809f = NEW.c_0560809f AND r.c_53c6d71d = NEW.c_53c6d71d;
    IF NEW.c_6ee2c8f7 IS DISTINCT FROM COALESCE(maxn, 0) + 1 THEN RAISE EXCEPTION 'the attempts of an accounting event are contiguous from 1'; END IF;
    IF maxn IS NOT NULL THEN
        SELECT j.c_4e4c6448 INTO pstatus
          FROM t_00ad82e5 r JOIN t_f3158869 j ON j.c_14f317c6 = r.c_0f124fb2
         WHERE r.c_0560809f = NEW.c_0560809f AND r.c_53c6d71d = NEW.c_53c6d71d AND r.c_6ee2c8f7 = maxn;
        IF pstatus IS DISTINCT FROM 6 THEN RAISE EXCEPTION 'a new attempt of an accounting event exists only when the journal of the previous attempt is cancelled'; END IF;
    END IF;
    SELECT j.c_9882fcfa, j.c_4e4c6448 INTO jkey, jstatus FROM t_f3158869 j WHERE j.c_14f317c6 = NEW.c_0f124fb2;
    IF jkey IS DISTINCT FROM NEW.c_c75bc7c5 THEN RAISE EXCEPTION 'the journal of an accounting event record carries its event key'; END IF;
    IF jstatus IS NULL OR jstatus NOT IN (1, 2, 3, 4) THEN RAISE EXCEPTION 'the journal of a new accounting event record is neither cancelled nor reversed'; END IF;
    IF EXISTS (SELECT 1 FROM t_bc40bf96 e JOIN t_061f78a4 l ON l.c_08c41cf1 = e.c_534cee87
                WHERE e.c_031d67ef = NEW.c_0560809f AND e.c_430d5c31 = 1
                  AND EXISTS (SELECT 1 FROM t_4d4b251f p WHERE p.c_eb889fd0 = e.c_88eac513)
                  AND NOT EXISTS (SELECT 1 FROM t_9afd6699 x WHERE x.c_43925449 = l.c_08c41cf1 AND x.c_dc801d06 = l.c_98e17048)) THEN
        RAISE EXCEPTION 'every issued line of the document of an accounting event record has its issue line record';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_fe14bb9d BEFORE INSERT OR UPDATE OR DELETE ON t_00ad82e5 FOR EACH ROW EXECUTE FUNCTION f_dd07c6ca();
CREATE TRIGGER r_5cabf2d9 BEFORE TRUNCATE ON t_00ad82e5 FOR EACH STATEMENT EXECUTE FUNCTION f_dd07c6ca();
REVOKE ALL ON TABLE t_00ad82e5 FROM PUBLIC;

-- the LINE guard: append-only, same transaction id, same transaction as its header, the issued line, the link
CREATE FUNCTION f_55a08b2c() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    ekind smallint; edoc uuid; eline uuid; lkind smallint; ldoc uuid; lfrom uuid;
BEGIN
    IF TG_LEVEL = 'STATEMENT' OR TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'accounting event record lines are append-only'; END IF;
    IF NEW.c_340551d2 <> txid_current() THEN RAISE EXCEPTION 'an accounting event record line carries the id of the transaction that writes it'; END IF;
    PERFORM 1 FROM t_00ad82e5 h
     WHERE h.c_0560809f = NEW.c_2c35ed0c AND h.c_53c6d71d = NEW.c_099fa18d AND h.c_6ee2c8f7 = NEW.c_2d989ef6
       AND h.xmin::text = (txid_current() & 4294967295)::text;
    IF NOT FOUND THEN RAISE EXCEPTION 'an accounting event record line is written only in the transaction that wrote its record'; END IF;
    SELECT e.c_430d5c31, e.c_031d67ef INTO ekind, edoc FROM t_bc40bf96 e WHERE e.c_534cee87 = NEW.c_c2ae8a59;
    IF ekind IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'an accounting event record line names an issued (outbound) event line'; END IF;
    IF NEW.c_46594af3 IS NULL THEN
        IF edoc IS DISTINCT FROM NEW.c_2c35ed0c THEN RAISE EXCEPTION 'the issued line of an accounting event record line without a link belongs to the document of its record'; END IF;
    ELSE
        SELECT k.c_9c158568, k.c_991145c6, k.c_e817adff INTO lkind, ldoc, lfrom FROM t_9551bdbe k WHERE k.c_7a1c8993 = NEW.c_46594af3;
        SELECT x.c_ba8e4cdf INTO eline FROM t_061f78a4 x
         WHERE x.c_08c41cf1 = NEW.c_c2ae8a59 AND x.c_98e17048 = NEW.c_41295eda;
        IF lkind NOT IN (2, 3) OR ldoc IS DISTINCT FROM NEW.c_2c35ed0c OR lfrom IS DISTINCT FROM eline THEN
            RAISE EXCEPTION 'the link of an accounting event record line joins the issued line to the document of its record';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_2f15c3b8 BEFORE INSERT OR UPDATE OR DELETE ON t_e5ff4bdf FOR EACH ROW EXECUTE FUNCTION f_55a08b2c();
CREATE TRIGGER r_f5281711 BEFORE TRUNCATE ON t_e5ff4bdf FOR EACH STATEMENT EXECUTE FUNCTION f_55a08b2c();
REVOKE ALL ON TABLE t_e5ff4bdf FROM PUBLIC;

-- CHECK AT COMMIT of one attempt (read-only): lines exist, the journal carries the key, is balanced, and the attribution amounts equal its debit total
CREATE FUNCTION f_1a5d4421(p_document uuid, p_kind smallint, p_attempt integer) RETURNS void LANGUAGE plpgsql AS $$
DECLARE
    jid uuid; ekey varchar; jkey varchar; nlines bigint; recorded numeric; debit numeric; credit numeric;
BEGIN
    SELECT r.c_0f124fb2, r.c_c75bc7c5 INTO jid, ekey FROM t_00ad82e5 r
     WHERE r.c_0560809f = p_document AND r.c_53c6d71d = p_kind AND r.c_6ee2c8f7 = p_attempt;
    IF NOT FOUND THEN RAISE EXCEPTION 'an accounting event record line names its record'; END IF;
    SELECT count(*), COALESCE(sum(l.c_34838375 + l.c_f674e9fd), 0) INTO nlines, recorded FROM t_e5ff4bdf l
     WHERE l.c_2c35ed0c = p_document AND l.c_099fa18d = p_kind AND l.c_2d989ef6 = p_attempt;
    IF nlines = 0 THEN RAISE EXCEPTION 'an accounting event record has attribution lines'; END IF;
    SELECT j.c_9882fcfa INTO jkey FROM t_f3158869 j WHERE j.c_14f317c6 = jid;
    IF jkey IS DISTINCT FROM ekey THEN RAISE EXCEPTION 'the journal of an accounting event record carries its event key'; END IF;
    SELECT COALESCE(sum(x.c_c560d388), 0), COALESCE(sum(x.c_03200b86), 0) INTO debit, credit FROM t_783c8d98 x WHERE x.c_39596059 = jid;
    IF debit <> credit THEN RAISE EXCEPTION 'the journal of an accounting event record is balanced'; END IF;
    IF debit <> recorded THEN RAISE EXCEPTION 'the attribution amounts of an accounting event record equal the debit total of its journal'; END IF;
END;
$$;

CREATE FUNCTION f_642963ac() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM f_1a5d4421(NEW.c_0560809f, NEW.c_53c6d71d, NEW.c_6ee2c8f7);
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_9536dc93 AFTER INSERT ON t_00ad82e5 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_642963ac();

CREATE FUNCTION f_2c2baac4() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM f_1a5d4421(NEW.c_2c35ed0c, NEW.c_099fa18d, NEW.c_2d989ef6);
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_dc1fc9a6 AFTER INSERT ON t_e5ff4bdf DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_2c2baac4();

-- the LATE-LINK GUARD on the document link table (Invoices links only; the 0030 and 0045 lock order; read-only after the locks)
CREATE FUNCTION f_159cf61a() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    tmode smallint;
BEGIN
    IF NEW.c_9c158568 <> 2 THEN RETURN NEW; END IF;
    PERFORM 1 FROM t_04d17dc0 d WHERE d.c_cceb8d4c IN (NEW.c_dcc9ea43, NEW.c_991145c6) ORDER BY d.c_cceb8d4c FOR SHARE;
    PERFORM 1 FROM t_33fca2e4 l WHERE l.c_57d9a479 IN (NEW.c_e817adff, NEW.c_8702ed66) ORDER BY l.c_57d9a479 FOR NO KEY UPDATE;
    SELECT d.c_523bf0a9 INTO tmode FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_991145c6;
    IF EXISTS (SELECT 1 FROM t_00ad82e5 r JOIN t_f3158869 j ON j.c_14f317c6 = r.c_0f124fb2
                WHERE r.c_0560809f = NEW.c_991145c6 AND j.c_4e4c6448 <> 6) THEN
        RAISE EXCEPTION 'an invoice link is never added after the cost of goods sold reclassification of the invoice is recorded';
    END IF;
    IF tmode = 2 AND EXISTS (SELECT 1 FROM t_f3158869 j WHERE j.c_9882fcfa = 'commdoc:' || NEW.c_991145c6::text || ':accounting:revenue' AND j.c_4e4c6448 <> 6) THEN
        RAISE EXCEPTION 'an invoice link is never added to a separate-mode invoice whose revenue is already posted';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_301d0ffc BEFORE INSERT ON t_9551bdbe FOR EACH ROW EXECUTE FUNCTION f_159cf61a();
