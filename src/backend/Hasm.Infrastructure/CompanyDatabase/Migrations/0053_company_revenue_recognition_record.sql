-- Migration 0053: the revenue recognition and unbilled reconciliation record, the cancellation database guard and the reconciliation late-link guard (Phase 3.13 S4d-6c, designs docs/PHASE-3.13-S4D-6-DESIGN.md section 3.4 and
-- docs/PHASE-3.13-S4D-6-ZERO-VALUE-ADDENDUM.md sections 2 to 4, owner decisions D-336, D-354 and the owner answer OWNER-S4D-6-ZERO-VALUE of 2026-12-03 (option 2), decision D-394).
-- Forward-only and ADDITIVE: TWO new append-only tables with their structural guards, ONE DEFERRED outcome-aware check on both, ONE new BEFORE INSERT trigger on the document link table (the reconciliation late-link guard) and ONE new BEFORE UPDATE
-- trigger on the commercial document table (the cancellation guard). No existing function, trigger, constraint, table or row is replaced, dropped, read for change or modified; nothing is seeded and nothing is backfilled. Nothing writes to these
-- tables yet (production behaviour is unchanged: ClearingEnabled stays false, nothing activates it).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0053-revenue-recognition-record.cjs (logical dictionary: CompanySchema.RevenueRecognitionRecord.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (1): the RECOGNIZED-AMOUNT / INVOICE-LINK RECORD, designed for re-creation like 0052. A HEADER row per ATTEMPT, UNIQUE per (document, event kind, attempt), attempts contiguous from 1. Event kind 1 = REVENUE RECOGNITION of a revenue carrier
-- (a delivery of a separate-mode pair, or a direct-mode invoice; its key is commdoc:<document>:accounting:revenue); event kind 2 = UNBILLED RECONCILIATION of a separate-mode invoice (its key is commdoc:<document>:accounting:reconciliation).
-- EXPLICIT OUTCOME (addendum section 3): outcome 1 = JOURNALED (the journal is the proof: NOT NULL, UNIQUE, exists, carries the event key, neither cancelled nor reversed at insert); outcome 2 = NO_JOURNAL_ZERO_VALUE (the planner returned
-- NoJournalRequired: journal NULL and a zero_reason of 1 = zero net recognition, 2 = zero release of a reconciliation, 3 = rounded share or zero remainder of a valued line; reason 2 exactly for kind 2). The outcome is fixed at INSERT and the table is
-- append-only, so a record can never change its meaning. A new attempt exists only when the previous attempt is an outcome 1 record whose journal is CANCELLED (a Reversed journal keeps its key; an outcome 2 record is never superseded).
-- LINES (one table for both kinds): kind 1 lines name the document line recognised, its quantity, gross, discount and net (net = gross minus discount) and the final flag, and, for a STOCK-BEARING (goods) line, the outbound physical event line (0051 / 0052
-- precedent); a non-goods line has NO event line (the NULL-versus-goods rule reads other tables, so it is a trigger guard, never a CHECK). Kind 2 lines name the Invoices link (kind 2, into the document of the record), the invoice line, the reconciled kind 1
-- line (its delivery line is the one the link leaves), the reconciled quantity (the link quantity), the released amount (>= 0: cumulative rounding legitimately releases 0 on a non-final link) and the final flag.
-- STRUCTURAL GUARDS of every header (BEFORE INSERT; the same function refuses UPDATE, DELETE and TRUNCATE): append-only; carries the id of the writing transaction; READ COMMITTED only; the document row is locked FOR UPDATE FIRST (0052 precedent) and must
-- be APPROVED, its mode is the stored mode, a kind 1 record belongs to an executing document (a delivery, or a direct-mode invoice) and a kind 2 record to a separate-mode invoice; contiguous attempts; outcome 1 checks the journal; outcome 2 refuses when ANY
-- journal that is not cancelled exists under the key of the record.
-- STRUCTURAL GUARDS of every line (BEFORE INSERT; the same function refuses UPDATE, DELETE and TRUNCATE): append-only; written ONLY in the transaction that wrote its header (the xmin precedent of 0022, 0049, 0051 and 0052); an outcome 2 line has amount 0.
-- Kind 1: the document line belongs to the document of the record and the recorded quantity is its whole quantity; a goods line names an outbound event line of the same document and the same document line with the same quantity, a non-goods line names none;
-- no other LIVE record line names the same document line or event line. Kind 2: the link is an Invoices link into the invoice line of the document of the record with the recorded quantity; the reconciled kind 1 line is the delivery line the link leaves;
-- the delivery line is locked FOR NO KEY UPDATE (the 0045 order) and THEN the recognition must be live (outcome 1: its journal is POSTED and no journal that is not cancelled reverses it; outcome 2: nothing further); the delivery line has no return link;
-- the cumulative reconciled quantity and amount of that delivery line over all LIVE attempts never exceed the recognition; the final flag is exactly (cumulative quantity = recognised quantity) and a final line brings the cumulative amount to exactly the recognised
-- net (no residual can strand in the unbilled account). The cumulative-rounding amount of a non-final link is judged by the service and the pure judge, not re-derived here.
-- CHECK AT COMMIT (DEFERRED, on the header and on every line, one new function): the record has lines; outcome 1: the journal carries the key, is balanced and its debit total equals the recorded amount (kind 1 under gross presentation: the gross, else the net
-- or the released amount); outcome 2: the journal is NULL, every amount is 0 (the gross too under gross presentation: a fully discounted gross-presentation line is a non-zero event that needs a journal) and no journal that is not cancelled exists under the key. Checking after the last line means SET CONSTRAINTS ALL IMMEDIATE can only move the check, never skip it.
--
-- WHAT THIS IS (2): the RECONCILIATION LATE-LINK GUARD (its own D-354 ledger row). A NEW function and a NEW BEFORE INSERT trigger on the document link table (the 0030, 0045 and 0052 functions are not replaced and their triggers are not touched). For an Invoices
-- (kind 2) link ONLY it refuses the link when the invoice has a journal under its reconciliation key that is not cancelled, or a LIVE kind 2 record header of EITHER outcome. Same lock order as 0030, 0045 and 0052 (the two documents FOR SHARE in id order, then the
-- two lines FOR NO KEY UPDATE in id order, before anything is read), read-only afterwards, so the result does not depend on the firing order of the BEFORE INSERT triggers of the table.
--
-- WHAT THIS IS (3): the CANCELLATION GUARD (D-354 ledger row, plan risk 9), the exact shape of 0044: a NEW function and a NEW BEFORE UPDATE trigger on the commercial document table. An APPROVED document cannot leave the approved status or change its party,
-- currency, date or mode when a journal that is not cancelled exists under ANY of its three accounting keys (revenue, reconciliation, cogs; equality lookups on the source key index, no LIKE), or a LIVE header of the 0052 record or of this migration exists
-- (an outcome 2 header is live for good). As in 0044, READ COMMITTED is required only when the status leaves Approved. A cancelled journal frees the key. The guard is strict only on documents that have an accounting effect; production writes none today.

CREATE TABLE t_4eab877c (
    c_ae85edf7 uuid NOT NULL,
    c_df133f10 smallint NOT NULL,
    c_51e73a32 integer NOT NULL,
    c_f22317b0 varchar(100) NOT NULL,
    c_e4c26796 smallint NOT NULL,
    c_a5a31523 smallint NULL,
    c_572cad54 smallint NOT NULL,
    c_ab5bf5a6 smallint NOT NULL,
    c_a3e244b3 uuid NOT NULL,
    c_49fca745 uuid NOT NULL,
    c_f139f315 uuid NULL,
    c_c6e06126 uuid NULL,
    c_7ff1783e uuid NOT NULL,
    c_d1e323b4 timestamptz NOT NULL,
    c_128cd4af bigint NOT NULL DEFAULT txid_current(),
    CONSTRAINT k_e7bba793 PRIMARY KEY (c_ae85edf7, c_df133f10, c_51e73a32),
    CONSTRAINT k_7486259c UNIQUE (c_c6e06126),
    CONSTRAINT k_f457cdbc FOREIGN KEY (c_ae85edf7) REFERENCES t_04d17dc0 (c_cceb8d4c),
    CONSTRAINT k_af155a2c FOREIGN KEY (c_a3e244b3) REFERENCES t_a783eb36 (c_e2afaeeb),
    CONSTRAINT k_1abfbe7d FOREIGN KEY (c_49fca745) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_ad49b9b6 FOREIGN KEY (c_f139f315) REFERENCES t_11d107a9 (c_29a86598),
    CONSTRAINT k_7ed14922 FOREIGN KEY (c_c6e06126) REFERENCES t_f3158869 (c_14f317c6),
    CONSTRAINT k_ab2678ed CHECK (
        c_df133f10 IN (1, 2) AND c_51e73a32 >= 1
        AND c_e4c26796 IN (1, 2) AND c_572cad54 IN (1, 2) AND c_ab5bf5a6 IN (1, 2)
        AND ((c_df133f10 = 1 AND c_f22317b0 = 'commdoc:' || c_ae85edf7::text || ':accounting:revenue')
          OR (c_df133f10 = 2 AND c_f22317b0 = 'commdoc:' || c_ae85edf7::text || ':accounting:reconciliation'))
    ),
    CONSTRAINT k_1e1168ca CHECK (
        (c_e4c26796 = 1 AND c_c6e06126 IS NOT NULL AND c_a5a31523 IS NULL)
        OR (c_e4c26796 = 2 AND c_c6e06126 IS NULL AND c_a5a31523 IS NOT NULL AND c_a5a31523 IN (1, 2, 3)
            AND ((c_df133f10 = 2) = (c_a5a31523 = 2)))
    ),
    CONSTRAINT k_ab3f7d10 CHECK (
        (c_f139f315 IS NULL OR c_f139f315 <> c_49fca745)
        AND ((c_df133f10 = 1 AND ((c_572cad54 = 1 AND c_f139f315 IS NULL)
                                                           OR (c_572cad54 = 2 AND c_f139f315 IS NOT NULL)))
          OR (c_df133f10 = 2 AND c_572cad54 = 2 AND c_f139f315 IS NULL))
    )
);

CREATE TABLE t_fa1d79a8 (
    c_f9527cca uuid NOT NULL,
    c_494b458e smallint NOT NULL,
    c_421bfbcd integer NOT NULL,
    c_fb94b8e1 integer NOT NULL,
    c_87cf858c uuid NOT NULL,
    c_e848588e uuid NULL,
    c_06efd13b integer NULL,
    c_7079510a uuid NULL,
    c_010da823 uuid NULL,
    c_dab77dfa smallint NULL,
    c_e4533a7a integer NULL,
    c_35201f6b integer NULL,
    c_75ffb779 numeric(28,10) NOT NULL,
    c_355ab605 numeric(28,6) NULL,
    c_426d4996 numeric(28,6) NULL,
    c_ab366b6f numeric(28,6) NOT NULL,
    c_2d976b12 boolean NOT NULL,
    c_46d509a0 bigint NOT NULL DEFAULT txid_current(),
    CONSTRAINT k_39f0214f PRIMARY KEY (c_f9527cca, c_494b458e, c_421bfbcd, c_fb94b8e1),
    CONSTRAINT k_13fd5f34 FOREIGN KEY (c_f9527cca, c_494b458e, c_421bfbcd) REFERENCES t_4eab877c (c_ae85edf7, c_df133f10, c_51e73a32),
    CONSTRAINT k_0e374621 FOREIGN KEY (c_87cf858c) REFERENCES t_33fca2e4 (c_57d9a479),
    CONSTRAINT k_169d0fe3 FOREIGN KEY (c_e848588e, c_06efd13b) REFERENCES t_061f78a4 (c_08c41cf1, c_98e17048),
    CONSTRAINT k_5bd7aae6 FOREIGN KEY (c_7079510a) REFERENCES t_9551bdbe (c_7a1c8993),
    CONSTRAINT k_36f55e47 FOREIGN KEY (c_010da823, c_dab77dfa, c_e4533a7a, c_35201f6b) REFERENCES t_fa1d79a8 (c_f9527cca, c_494b458e, c_421bfbcd, c_fb94b8e1),
    CONSTRAINT k_e142ebd5 CHECK (
        c_fb94b8e1 BETWEEN 1 AND 10000 AND c_75ffb779 > 0
        AND (c_e848588e IS NULL) = (c_06efd13b IS NULL)
        AND (c_06efd13b IS NULL OR c_06efd13b BETWEEN 1 AND 10000)
        AND (
            (c_494b458e = 1 AND c_7079510a IS NULL AND c_010da823 IS NULL AND c_dab77dfa IS NULL
                AND c_e4533a7a IS NULL AND c_35201f6b IS NULL
                AND c_355ab605 IS NOT NULL AND c_426d4996 IS NOT NULL AND c_355ab605 >= 0 AND c_426d4996 >= 0
                AND c_426d4996 <= c_355ab605 AND c_ab366b6f = c_355ab605 - c_426d4996)
            OR (c_494b458e = 2 AND c_7079510a IS NOT NULL AND c_010da823 IS NOT NULL AND c_dab77dfa = 1
                AND c_e4533a7a IS NOT NULL AND c_35201f6b IS NOT NULL AND c_e848588e IS NULL
                AND c_355ab605 IS NULL AND c_426d4996 IS NULL AND c_ab366b6f >= 0)
        )
    )
);
CREATE UNIQUE INDEX k_761949e8 ON t_fa1d79a8 (c_f9527cca, c_494b458e, c_421bfbcd, c_87cf858c, COALESCE(c_7079510a, '00000000-0000-0000-0000-000000000000'::uuid));
CREATE INDEX k_6b49b19f ON t_fa1d79a8 (c_87cf858c);
CREATE INDEX k_9e381329 ON t_fa1d79a8 (c_e848588e, c_06efd13b);
CREATE INDEX k_7b58090a ON t_fa1d79a8 (c_7079510a);
CREATE INDEX k_bc8ec8ac ON t_fa1d79a8 (c_010da823, c_dab77dfa, c_e4533a7a, c_35201f6b);

-- the HEADER guard: append-only, same transaction id, READ COMMITTED, the document row locked FIRST, its status, mode and role, contiguous attempts, the journal (outcome 1) or no journal (outcome 2)
CREATE FUNCTION f_4d41607e() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    maxn integer; pout smallint; pstatus smallint; jkey varchar; jstatus smallint; dstatus smallint; dmode smallint; drole smallint;
BEGIN
    IF TG_LEVEL = 'STATEMENT' OR TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'revenue recognition records are append-only'; END IF;
    IF NEW.c_128cd4af <> txid_current() THEN RAISE EXCEPTION 'a revenue recognition record carries the id of the transaction that writes it'; END IF;
    IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'a revenue recognition record is written at READ COMMITTED only'; END IF;
    SELECT d.c_8cb62046, d.c_523bf0a9, d.c_5ac883b2 INTO dstatus, dmode, drole
      FROM t_04d17dc0 d WHERE d.c_cceb8d4c = NEW.c_ae85edf7 FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'a revenue recognition record names an existing document'; END IF;
    IF dstatus IS DISTINCT FROM 3 THEN RAISE EXCEPTION 'a revenue recognition record belongs to an approved document'; END IF;
    IF NEW.c_572cad54 IS DISTINCT FROM dmode THEN RAISE EXCEPTION 'the mode of a revenue recognition record is the mode of its document'; END IF;
    IF NEW.c_df133f10 = 1 AND NOT (drole = 2 OR (drole = 1 AND dmode = 1)) THEN RAISE EXCEPTION 'a revenue recognition (kind 1) belongs to a delivery or to a direct-mode invoice'; END IF;
    IF NEW.c_df133f10 = 2 AND NOT (drole = 1 AND dmode = 2) THEN RAISE EXCEPTION 'an unbilled reconciliation (kind 2) belongs to a separate-mode invoice'; END IF;
    SELECT max(r.c_51e73a32) INTO maxn FROM t_4eab877c r
     WHERE r.c_ae85edf7 = NEW.c_ae85edf7 AND r.c_df133f10 = NEW.c_df133f10;
    IF NEW.c_51e73a32 IS DISTINCT FROM COALESCE(maxn, 0) + 1 THEN RAISE EXCEPTION 'the attempts of a revenue recognition record are contiguous from 1'; END IF;
    IF maxn IS NOT NULL THEN
        SELECT r.c_e4c26796, j.c_4e4c6448 INTO pout, pstatus
          FROM t_4eab877c r LEFT JOIN t_f3158869 j ON j.c_14f317c6 = r.c_c6e06126
         WHERE r.c_ae85edf7 = NEW.c_ae85edf7 AND r.c_df133f10 = NEW.c_df133f10 AND r.c_51e73a32 = maxn;
        IF pout IS DISTINCT FROM 1 OR pstatus IS DISTINCT FROM 6 THEN RAISE EXCEPTION 'a new attempt of a revenue recognition record exists only when the previous attempt is a journaled record whose journal is cancelled'; END IF;
    END IF;
    IF NEW.c_e4c26796 = 1 THEN
        SELECT j.c_9882fcfa, j.c_4e4c6448 INTO jkey, jstatus FROM t_f3158869 j WHERE j.c_14f317c6 = NEW.c_c6e06126;
        IF jkey IS DISTINCT FROM NEW.c_f22317b0 THEN RAISE EXCEPTION 'the journal of a revenue recognition record carries its event key'; END IF;
        IF jstatus IS NULL OR jstatus NOT IN (1, 2, 3, 4) THEN RAISE EXCEPTION 'the journal of a new revenue recognition record is neither cancelled nor reversed'; END IF;
    ELSE
        IF EXISTS (SELECT 1 FROM t_f3158869 j WHERE j.c_9882fcfa = NEW.c_f22317b0 AND j.c_4e4c6448 <> 6) THEN
            RAISE EXCEPTION 'a zero-value revenue recognition record has no journal under its event key';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_877c750b BEFORE INSERT OR UPDATE OR DELETE ON t_4eab877c FOR EACH ROW EXECUTE FUNCTION f_4d41607e();
CREATE TRIGGER r_4290b27d BEFORE TRUNCATE ON t_4eab877c FOR EACH STATEMENT EXECUTE FUNCTION f_4d41607e();
REVOKE ALL ON TABLE t_4eab877c FROM PUBLIC;

-- the LINE guard: append-only, same transaction id, same transaction as its header, then the rules of kind 1 and kind 2
CREATE FUNCTION f_003c7f0b() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    hout smallint; ldoc uuid; lqty numeric; litem uuid; itype smallint;
    ekind smallint; edoc uuid; eline uuid; eqty numeric;
    lkkind smallint; lkfromdoc uuid; lkfromline uuid; lktodoc uuid; lktoline uuid; lkqty numeric;
    rdoc uuid; rline uuid; rqty numeric; ramount numeric; rout smallint; rjournal uuid; rstatus smallint; cumq numeric; cuma numeric;
BEGIN
    IF TG_LEVEL = 'STATEMENT' OR TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'revenue recognition record lines are append-only'; END IF;
    IF NEW.c_46d509a0 <> txid_current() THEN RAISE EXCEPTION 'a revenue recognition record line carries the id of the transaction that writes it'; END IF;
    SELECT h.c_e4c26796 INTO hout FROM t_4eab877c h
     WHERE h.c_ae85edf7 = NEW.c_f9527cca AND h.c_df133f10 = NEW.c_494b458e AND h.c_51e73a32 = NEW.c_421bfbcd
       AND h.xmin::text = (txid_current() & 4294967295)::text;
    IF NOT FOUND THEN RAISE EXCEPTION 'a revenue recognition record line is written only in the transaction that wrote its record'; END IF;
    IF hout = 2 AND NEW.c_ab366b6f <> 0 THEN RAISE EXCEPTION 'a line of a zero-value revenue recognition record has amount 0'; END IF;
    SELECT l.c_84431fb3, l.c_30743cc1, l.c_48ec30ff INTO ldoc, lqty, litem
      FROM t_33fca2e4 l WHERE l.c_57d9a479 = NEW.c_87cf858c;
    IF ldoc IS DISTINCT FROM NEW.c_f9527cca THEN RAISE EXCEPTION 'a revenue recognition record line names a line of the document of its record'; END IF;
    IF NEW.c_494b458e = 1 THEN
        IF NEW.c_75ffb779 <> lqty THEN RAISE EXCEPTION 'a revenue recognition line carries the whole quantity of its document line'; END IF;
        SELECT i.c_74e6031c INTO itype FROM t_2f2a7184 i WHERE i.c_be51f22e = litem;
        IF itype = 1 THEN
            IF NEW.c_e848588e IS NULL THEN RAISE EXCEPTION 'a stock line of a revenue recognition record names its outbound event line'; END IF;
            SELECT e.c_430d5c31, e.c_031d67ef INTO ekind, edoc FROM t_bc40bf96 e WHERE e.c_534cee87 = NEW.c_e848588e;
            SELECT x.c_ba8e4cdf, x.c_4edc86fb INTO eline, eqty FROM t_061f78a4 x
             WHERE x.c_08c41cf1 = NEW.c_e848588e AND x.c_98e17048 = NEW.c_06efd13b;
            IF ekind IS DISTINCT FROM 1 OR edoc IS DISTINCT FROM NEW.c_f9527cca OR eline IS DISTINCT FROM NEW.c_87cf858c OR eqty IS DISTINCT FROM NEW.c_75ffb779 THEN
                RAISE EXCEPTION 'the event line of a revenue recognition line is an outbound event line of the same document and the same document line with the same quantity';
            END IF;
        ELSE
            IF NEW.c_e848588e IS NOT NULL THEN RAISE EXCEPTION 'a non-stock line of a revenue recognition record names no event line'; END IF;
        END IF;
        IF EXISTS (SELECT 1 FROM t_fa1d79a8 o
                     JOIN t_4eab877c oh ON oh.c_ae85edf7 = o.c_f9527cca AND oh.c_df133f10 = o.c_494b458e AND oh.c_51e73a32 = o.c_421bfbcd
                     LEFT JOIN t_f3158869 oj ON oj.c_14f317c6 = oh.c_c6e06126
                    WHERE o.c_494b458e = 1
                      AND (o.c_87cf858c = NEW.c_87cf858c
                           OR (NEW.c_e848588e IS NOT NULL AND o.c_e848588e = NEW.c_e848588e AND o.c_06efd13b = NEW.c_06efd13b))
                      AND o.c_421bfbcd <> NEW.c_421bfbcd
                      AND (oh.c_e4c26796 = 2 OR oj.c_4e4c6448 <> 6)) THEN
            RAISE EXCEPTION 'a document line or event line has at most one live revenue recognition line';
        END IF;
    ELSE
        SELECT k.c_9c158568, k.c_dcc9ea43, k.c_e817adff, k.c_991145c6, k.c_8702ed66, k.c_b7e71c2d
          INTO lkkind, lkfromdoc, lkfromline, lktodoc, lktoline, lkqty FROM t_9551bdbe k WHERE k.c_7a1c8993 = NEW.c_7079510a;
        IF lkkind IS DISTINCT FROM 2 OR lktodoc IS DISTINCT FROM NEW.c_f9527cca OR lktoline IS DISTINCT FROM NEW.c_87cf858c OR lkqty IS DISTINCT FROM NEW.c_75ffb779 THEN
            RAISE EXCEPTION 'the link of a reconciliation line is an Invoices link into the invoice line of the document of its record with the recorded quantity';
        END IF;
        SELECT r.c_f9527cca, r.c_87cf858c INTO rdoc, rline FROM t_fa1d79a8 r
         WHERE r.c_f9527cca = NEW.c_010da823 AND r.c_494b458e = NEW.c_dab77dfa
           AND r.c_421bfbcd = NEW.c_e4533a7a AND r.c_fb94b8e1 = NEW.c_35201f6b;
        IF NOT FOUND OR rdoc IS DISTINCT FROM lkfromdoc OR rline IS DISTINCT FROM lkfromline THEN RAISE EXCEPTION 'a reconciliation line reconciles the delivery line its link leaves'; END IF;
        PERFORM 1 FROM t_33fca2e4 d WHERE d.c_57d9a479 = rline FOR NO KEY UPDATE;
        SELECT r.c_75ffb779, r.c_ab366b6f, h.c_e4c26796, h.c_c6e06126 INTO rqty, ramount, rout, rjournal
          FROM t_fa1d79a8 r JOIN t_4eab877c h ON h.c_ae85edf7 = r.c_f9527cca AND h.c_df133f10 = r.c_494b458e AND h.c_51e73a32 = r.c_421bfbcd
         WHERE r.c_f9527cca = NEW.c_010da823 AND r.c_494b458e = NEW.c_dab77dfa
           AND r.c_421bfbcd = NEW.c_e4533a7a AND r.c_fb94b8e1 = NEW.c_35201f6b;
        IF rout = 1 THEN
            SELECT j.c_4e4c6448 INTO rstatus FROM t_f3158869 j WHERE j.c_14f317c6 = rjournal;
            IF rstatus IS DISTINCT FROM 4 THEN RAISE EXCEPTION 'the recognition a reconciliation line reconciles has a posted journal'; END IF;
            IF EXISTS (SELECT 1 FROM t_f3158869 j2 WHERE j2.c_e11acf50 = rjournal AND j2.c_4e4c6448 <> 6) THEN
                RAISE EXCEPTION 'the recognition a reconciliation line reconciles is not being reversed';
            END IF;
        END IF;
        IF EXISTS (SELECT 1 FROM t_9551bdbe k3 WHERE k3.c_e817adff = rline AND k3.c_9c158568 = 3) THEN
            RAISE EXCEPTION 'a delivery line with a return link is not reconciled';
        END IF;
        SELECT COALESCE(sum(l2.c_75ffb779), 0), COALESCE(sum(l2.c_ab366b6f), 0) INTO cumq, cuma
          FROM t_fa1d79a8 l2
          JOIN t_fa1d79a8 r2 ON r2.c_f9527cca = l2.c_010da823 AND r2.c_494b458e = l2.c_dab77dfa
               AND r2.c_421bfbcd = l2.c_e4533a7a AND r2.c_fb94b8e1 = l2.c_35201f6b
          JOIN t_4eab877c h2 ON h2.c_ae85edf7 = l2.c_f9527cca AND h2.c_df133f10 = l2.c_494b458e AND h2.c_51e73a32 = l2.c_421bfbcd
          LEFT JOIN t_f3158869 j2 ON j2.c_14f317c6 = h2.c_c6e06126
         WHERE l2.c_494b458e = 2 AND r2.c_f9527cca = rdoc AND r2.c_87cf858c = rline
           AND (h2.c_e4c26796 = 2 OR j2.c_4e4c6448 <> 6);
        cumq := cumq + NEW.c_75ffb779;
        cuma := cuma + NEW.c_ab366b6f;
        IF cumq > rqty THEN RAISE EXCEPTION 'the reconciled quantity of a delivery line never exceeds its recognised quantity'; END IF;
        IF cuma > ramount THEN RAISE EXCEPTION 'the reconciled amount of a delivery line never exceeds its recognised net'; END IF;
        IF NEW.c_2d976b12 IS DISTINCT FROM (cumq = rqty) THEN RAISE EXCEPTION 'a reconciliation line is final exactly when the reconciled quantity equals the recognised quantity'; END IF;
        IF NEW.c_2d976b12 AND cuma <> ramount THEN RAISE EXCEPTION 'a final reconciliation line brings the reconciled amount to exactly the recognised net'; END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_b30f8145 BEFORE INSERT OR UPDATE OR DELETE ON t_fa1d79a8 FOR EACH ROW EXECUTE FUNCTION f_003c7f0b();
CREATE TRIGGER r_0cbd71e9 BEFORE TRUNCATE ON t_fa1d79a8 FOR EACH STATEMENT EXECUTE FUNCTION f_003c7f0b();
REVOKE ALL ON TABLE t_fa1d79a8 FROM PUBLIC;

-- CHECK AT COMMIT of one attempt (read-only): lines exist; outcome 1: the journal carries the key, is balanced and its debit total equals the recorded amount; outcome 2: no journal, every amount 0, no live journal under the key
CREATE FUNCTION f_074a98af(p_document uuid, p_kind smallint, p_attempt integer) RETURNS void LANGUAGE plpgsql AS $$
DECLARE
    hout smallint; jid uuid; ekey varchar; pres smallint; jkey varchar; nlines bigint; recorded numeric; netsum numeric; debit numeric; credit numeric;
BEGIN
    SELECT r.c_e4c26796, r.c_c6e06126, r.c_f22317b0, r.c_ab5bf5a6 INTO hout, jid, ekey, pres FROM t_4eab877c r
     WHERE r.c_ae85edf7 = p_document AND r.c_df133f10 = p_kind AND r.c_51e73a32 = p_attempt;
    IF NOT FOUND THEN RAISE EXCEPTION 'a revenue recognition record line names its record'; END IF;
    SELECT count(*), COALESCE(sum(CASE WHEN p_kind = 1 AND pres = 1 THEN l.c_355ab605 ELSE l.c_ab366b6f END), 0), COALESCE(sum(l.c_ab366b6f), 0) INTO nlines, recorded, netsum
      FROM t_fa1d79a8 l
     WHERE l.c_f9527cca = p_document AND l.c_494b458e = p_kind AND l.c_421bfbcd = p_attempt;
    IF nlines = 0 THEN RAISE EXCEPTION 'a revenue recognition record has lines'; END IF;
    IF hout = 1 THEN
        SELECT j.c_9882fcfa INTO jkey FROM t_f3158869 j WHERE j.c_14f317c6 = jid;
        IF jkey IS DISTINCT FROM ekey THEN RAISE EXCEPTION 'the journal of a revenue recognition record carries its event key'; END IF;
        SELECT COALESCE(sum(x.c_c560d388), 0), COALESCE(sum(x.c_03200b86), 0) INTO debit, credit FROM t_783c8d98 x WHERE x.c_39596059 = jid;
        IF debit <> credit THEN RAISE EXCEPTION 'the journal of a revenue recognition record is balanced'; END IF;
        IF debit <> recorded THEN RAISE EXCEPTION 'the recorded amounts of a revenue recognition record equal the debit total of its journal'; END IF;
    ELSE
        IF netsum <> 0 OR recorded <> 0 THEN RAISE EXCEPTION 'every amount of a zero-value revenue recognition record is zero'; END IF;
        IF EXISTS (SELECT 1 FROM t_f3158869 j WHERE j.c_9882fcfa = ekey AND j.c_4e4c6448 <> 6) THEN
            RAISE EXCEPTION 'a zero-value revenue recognition record has no journal under its event key';
        END IF;
    END IF;
END;
$$;

CREATE FUNCTION f_a7ebdb2f() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM f_074a98af(NEW.c_ae85edf7, NEW.c_df133f10, NEW.c_51e73a32);
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_fe301375 AFTER INSERT ON t_4eab877c DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_a7ebdb2f();

CREATE FUNCTION f_05bbc15a() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM f_074a98af(NEW.c_f9527cca, NEW.c_494b458e, NEW.c_421bfbcd);
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER r_cc701e6d AFTER INSERT ON t_fa1d79a8 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION f_05bbc15a();

-- the RECONCILIATION LATE-LINK GUARD on the document link table (Invoices links only; the 0030, 0045 and 0052 lock order; read-only after the locks)
CREATE FUNCTION f_a31bb306() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.c_9c158568 <> 2 THEN RETURN NEW; END IF;
    PERFORM 1 FROM t_04d17dc0 d WHERE d.c_cceb8d4c IN (NEW.c_dcc9ea43, NEW.c_991145c6) ORDER BY d.c_cceb8d4c FOR SHARE;
    PERFORM 1 FROM t_33fca2e4 l WHERE l.c_57d9a479 IN (NEW.c_e817adff, NEW.c_8702ed66) ORDER BY l.c_57d9a479 FOR NO KEY UPDATE;
    IF EXISTS (SELECT 1 FROM t_f3158869 j WHERE j.c_9882fcfa = 'commdoc:' || NEW.c_991145c6::text || ':accounting:reconciliation' AND j.c_4e4c6448 <> 6) THEN
        RAISE EXCEPTION 'an invoice link is never added to an invoice whose unbilled reconciliation is already posted';
    END IF;
    IF EXISTS (SELECT 1 FROM t_4eab877c r LEFT JOIN t_f3158869 j ON j.c_14f317c6 = r.c_c6e06126
                WHERE r.c_ae85edf7 = NEW.c_991145c6 AND r.c_df133f10 = 2 AND (r.c_e4c26796 = 2 OR j.c_4e4c6448 <> 6)) THEN
        RAISE EXCEPTION 'an invoice link is never added after the unbilled reconciliation of the invoice is recorded';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_3fceca99 BEFORE INSERT ON t_9551bdbe FOR EACH ROW EXECUTE FUNCTION f_a31bb306();

-- the CANCELLATION GUARD on the commercial document table: the exact shape of 0044 (f_447fc22d), reading accounting facts. READ COMMITTED is required only when the status leaves approved
CREATE FUNCTION f_a0af9081() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF OLD.c_8cb62046 = 3 AND (NEW.c_8cb62046 <> 3 OR NEW.c_b2463fae IS DISTINCT FROM OLD.c_b2463fae
       OR NEW.c_496bb3d6 IS DISTINCT FROM OLD.c_496bb3d6 OR NEW.c_e55881ff IS DISTINCT FROM OLD.c_e55881ff
       OR NEW.c_523bf0a9 IS DISTINCT FROM OLD.c_523bf0a9) THEN
        IF NEW.c_8cb62046 <> 3 AND current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'a status change of an approved document is written at READ COMMITTED only'; END IF;
        IF EXISTS (SELECT 1 FROM t_f3158869 j
                    WHERE j.c_9882fcfa IN ('commdoc:' || OLD.c_cceb8d4c::text || ':accounting:revenue', 'commdoc:' || OLD.c_cceb8d4c::text || ':accounting:reconciliation', 'commdoc:' || OLD.c_cceb8d4c::text || ':accounting:cogs')
                      AND j.c_4e4c6448 <> 6)
           OR EXISTS (SELECT 1 FROM t_00ad82e5 a JOIN t_f3158869 aj ON aj.c_14f317c6 = a.c_0f124fb2
                       WHERE a.c_0560809f = OLD.c_cceb8d4c AND aj.c_4e4c6448 <> 6)
           OR EXISTS (SELECT 1 FROM t_4eab877c r LEFT JOIN t_f3158869 rj ON rj.c_14f317c6 = r.c_c6e06126
                       WHERE r.c_ae85edf7 = OLD.c_cceb8d4c AND (r.c_e4c26796 = 2 OR rj.c_4e4c6448 <> 6)) THEN
            RAISE EXCEPTION 'an approved document that has an accounting effect cannot leave the approved status or change a material field';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER r_bbd0233a BEFORE UPDATE ON t_04d17dc0 FOR EACH ROW EXECUTE FUNCTION f_a0af9081();
